using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Tasklist.App.Models;
using Tasklist.App.Services;
using Tasklist.App.Services.Sync;
using Tasklist.Sync;

var tests = new (string Name, Func<Task> Test)[]
{
    ("Latest project edit wins", TestLatestProjectEditWinsAsync),
    ("Latest task tombstone wins", TestLatestTaskTombstoneWinsAsync),
    ("Sync DTOs serialize with camelCase", TestSyncDtoSerializationAsync),
    ("Database migration adds sync columns", TestMigrationAddsSyncColumnsAsync),
    ("Repository delete creates tombstone", TestRepositoryDeleteCreatesTombstoneAsync)
};

foreach (var test in tests)
{
    await test.Test();
    Console.WriteLine($"PASS {test.Name}");
}

static Task TestLatestProjectEditWinsAsync()
{
    var now = DateTimeOffset.UtcNow;
    var existing = new SyncProjectDto { Id = Guid.NewGuid(), Name = "Old", UpdatedAt = now };
    var incoming = new SyncProjectDto { Id = existing.Id, Name = "New", UpdatedAt = now.AddMinutes(1) };

    Assert.True(SyncConflictResolver.IncomingProjectWins(incoming, existing), "Newer incoming project should win.");
    Assert.False(SyncConflictResolver.IncomingProjectWins(existing, incoming), "Older incoming project should lose.");
    return Task.CompletedTask;
}

static Task TestLatestTaskTombstoneWinsAsync()
{
    var now = DateTimeOffset.UtcNow;
    var existing = new SyncTaskDto { Id = Guid.NewGuid(), Title = "Keep", UpdatedAt = now };
    var incomingDelete = new SyncTaskDto { Id = existing.Id, Title = "Keep", UpdatedAt = now, DeletedAt = now.AddMinutes(2) };

    Assert.True(SyncConflictResolver.IncomingTaskWins(incomingDelete, existing), "Newer delete tombstone should win.");
    Assert.Equal(incomingDelete.DeletedAt, SyncConflictResolver.GetChangedAt(incomingDelete), "DeletedAt should define tombstone recency.");
    return Task.CompletedTask;
}

static Task TestSyncDtoSerializationAsync()
{
    var request = new SyncExchangeRequest
    {
        DeviceId = "phone",
        DeviceName = "Phone",
        DeviceSecret = "secret",
        KnownServerRevision = 42,
        Tasks =
        {
            new SyncTaskDto
            {
                Id = Guid.NewGuid(),
                ProjectId = Guid.NewGuid(),
                Title = "Write tests",
                UpdatedAt = DateTimeOffset.UtcNow,
                CreatedAt = DateTimeOffset.UtcNow,
                SyncRevision = 5
            }
        }
    };

    var json = JsonSerializer.Serialize(request, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    Assert.Contains("\"knownServerRevision\":42", json, "Sync request should serialize known server cursor.");
    Assert.Contains("\"tasks\"", json, "Sync request should serialize task changes.");
    return Task.CompletedTask;
}

static async Task TestMigrationAddsSyncColumnsAsync()
{
    using var database = new TempDatabase();
    await using var connection = database.CreateConnection();
    await connection.OpenAsync();

    var legacy = connection.CreateCommand();
    legacy.CommandText =
        """
        CREATE TABLE Projects (
            Id TEXT PRIMARY KEY,
            Name TEXT NOT NULL,
            Color TEXT NOT NULL,
            SortOrder INTEGER NOT NULL,
            CreatedAt TEXT NOT NULL
        );

        CREATE TABLE Tasks (
            Id TEXT PRIMARY KEY,
            ProjectId TEXT NOT NULL,
            Title TEXT NOT NULL,
            Notes TEXT NOT NULL DEFAULT '',
            Status INTEGER NOT NULL,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NOT NULL,
            SortOrder INTEGER NOT NULL
        );
        """;
    await legacy.ExecuteNonQueryAsync();

    var initializer = new DatabaseInitializer(database);
    await initializer.InitializeAsync();

    Assert.True(await HasColumnAsync(database, "Projects", "UpdatedAt"), "Projects should gain UpdatedAt.");
    Assert.True(await HasColumnAsync(database, "Projects", "SyncRevision"), "Projects should gain SyncRevision.");
    Assert.True(await HasColumnAsync(database, "Tasks", "DeletedAt"), "Tasks should gain DeletedAt.");
    Assert.True(await HasColumnAsync(database, "Tasks", "UpdatedByDeviceId"), "Tasks should gain UpdatedByDeviceId.");
    Assert.True(await HasTableAsync(database, "SyncSettings"), "SyncSettings table should exist.");
    Assert.True(await HasTableAsync(database, "PairedPeers"), "PairedPeers table should exist.");
}

static async Task TestRepositoryDeleteCreatesTombstoneAsync()
{
    using var database = new TempDatabase();
    var eventHub = new AppEventHub();
    var initializer = new DatabaseInitializer(database);
    await initializer.InitializeAsync();

    var syncState = new SyncStateService(database);
    await syncState.EnsureInitializedAsync();

    var repository = new TaskRepository(database, eventHub, syncState);
    var project = (await repository.GetProjectsAsync()).First();
    var task = await repository.SaveTaskAsync(new GlobalTasklistItem
    {
        ProjectId = project.Id,
        Title = "Sync delete"
    });

    await repository.DeleteTaskAsync(task.Id);

    await using var connection = database.CreateConnection();
    await connection.OpenAsync();
    var command = connection.CreateCommand();
    command.CommandText = "SELECT DeletedAt, SyncRevision FROM Tasks WHERE Id = $id;";
    command.Parameters.AddWithValue("$id", task.Id.ToString());

    await using var reader = await command.ExecuteReaderAsync();
    Assert.True(await reader.ReadAsync(), "Deleted task row should remain as a tombstone.");
    Assert.False(reader.IsDBNull(0), "DeletedAt should be set on tombstones.");
    Assert.True(reader.GetInt64(1) > 0, "Tombstone should receive a sync revision.");

    var page = await repository.GetPagedTasksAsync(1, 10, TaskSortMode.Deadline);
    Assert.Equal(0, page.TotalCount, "Tombstoned tasks should be hidden from active task queries.");
}

static async Task<bool> HasColumnAsync(ISqliteConnectionFactory factory, string table, string column)
{
    await using var connection = factory.CreateConnection();
    await connection.OpenAsync();

    var command = connection.CreateCommand();
    command.CommandText = $"PRAGMA table_info({table});";

    await using var reader = await command.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
    }

    return false;
}

static async Task<bool> HasTableAsync(ISqliteConnectionFactory factory, string table)
{
    await using var connection = factory.CreateConnection();
    await connection.OpenAsync();

    var command = connection.CreateCommand();
    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $table;";
    command.Parameters.AddWithValue("$table", table);
    return Convert.ToInt32(await command.ExecuteScalarAsync()) == 1;
}

internal sealed class TempDatabase : ISqliteConnectionFactory, IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"sideflow-sync-tests-{Guid.NewGuid():N}.db");

    public SqliteConnection CreateConnection()
    {
        return new SqliteConnection($"Data Source={_path};Pooling=False");
    }

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}

internal static class Assert
{
    public static void True(bool value, string message)
    {
        if (!value)
        {
            throw new InvalidOperationException(message);
        }
    }

    public static void False(bool value, string message)
    {
        True(!value, message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{message} Expected '{expected}', got '{actual}'.");
        }
    }

    public static void Contains(string expected, string actual, string message)
    {
        if (!actual.Contains(expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(message);
        }
    }
}
