using Microsoft.Data.Sqlite;
using Tasklist.Mobile.Models;
using Tasklist.Sync;

namespace Tasklist.Mobile.Services;

public sealed class MobileTaskStore
{
    private readonly string _databasePath = Path.Combine(FileSystem.AppDataDirectory, "sideflow-mobile.db");

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(FileSystem.AppDataDirectory);

        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS MobileSettings (
                Id INTEGER PRIMARY KEY CHECK(Id = 1),
                DeviceId TEXT NOT NULL,
                DeviceName TEXT NOT NULL,
                Host TEXT NOT NULL,
                Port INTEGER NOT NULL,
                DesktopDeviceId TEXT NOT NULL,
                DeviceSecret TEXT NOT NULL,
                CertificateFingerprint TEXT NOT NULL,
                KnownServerRevision INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Projects (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Color TEXT NOT NULL,
                SortOrder INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL,
                SyncRevision INTEGER NOT NULL DEFAULT 0,
                UpdatedByDeviceId TEXT NOT NULL DEFAULT '',
                Dirty INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS Tasks (
                Id TEXT PRIMARY KEY,
                ProjectId TEXT NOT NULL,
                Title TEXT NOT NULL,
                Notes TEXT NOT NULL DEFAULT '',
                Status INTEGER NOT NULL,
                Priority INTEGER NOT NULL,
                DueAt TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL,
                SortOrder INTEGER NOT NULL,
                SyncRevision INTEGER NOT NULL DEFAULT 0,
                UpdatedByDeviceId TEXT NOT NULL DEFAULT '',
                Dirty INTEGER NOT NULL DEFAULT 1
            );
            """;

        await command.ExecuteNonQueryAsync();
        await EnsureSettingsAsync(connection);
        await EnsureInboxAsync(connection);
    }

    public async Task<MobileSyncSettings> GetSettingsAsync()
    {
        await InitializeAsync();

        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT DeviceId, DeviceName, Host, Port, DesktopDeviceId, DeviceSecret, CertificateFingerprint, KnownServerRevision
            FROM MobileSettings
            WHERE Id = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException("Mobile settings were not initialized.");
        }

        return new MobileSyncSettings
        {
            DeviceId = reader.GetString(0),
            DeviceName = reader.GetString(1),
            Host = reader.GetString(2),
            Port = reader.GetInt32(3),
            DesktopDeviceId = reader.GetString(4),
            DeviceSecret = reader.GetString(5),
            CertificateFingerprint = reader.GetString(6),
            KnownServerRevision = reader.GetInt64(7)
        };
    }

    public async Task SaveSettingsAsync(MobileSyncSettings settings)
    {
        await InitializeAsync();

        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE MobileSettings
            SET DeviceName = $deviceName,
                Host = $host,
                Port = $port,
                DesktopDeviceId = $desktopDeviceId,
                DeviceSecret = $deviceSecret,
                CertificateFingerprint = $certificateFingerprint,
                KnownServerRevision = $knownServerRevision
            WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$deviceName", settings.DeviceName);
        command.Parameters.AddWithValue("$host", settings.Host);
        command.Parameters.AddWithValue("$port", settings.Port);
        command.Parameters.AddWithValue("$desktopDeviceId", settings.DesktopDeviceId);
        command.Parameters.AddWithValue("$deviceSecret", settings.DeviceSecret);
        command.Parameters.AddWithValue("$certificateFingerprint", settings.CertificateFingerprint);
        command.Parameters.AddWithValue("$knownServerRevision", settings.KnownServerRevision);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<MobileProject>> GetProjectsAsync()
    {
        await InitializeAsync();

        var projects = new List<MobileProject>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Name, Color, SortOrder
            FROM Projects
            WHERE DeletedAt IS NULL
            ORDER BY SortOrder, Name;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            projects.Add(new MobileProject
            {
                Id = Guid.Parse(reader.GetString(0)),
                Name = reader.GetString(1),
                Color = reader.GetString(2),
                SortOrder = reader.GetInt32(3)
            });
        }

        return projects;
    }

    public async Task<IReadOnlyList<MobileTask>> GetTasksAsync()
    {
        await InitializeAsync();

        var tasks = new List<MobileTask>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, ProjectId, Title, Notes, Priority, DueAt, UpdatedAt
            FROM Tasks
            WHERE DeletedAt IS NULL AND Status = 0
            ORDER BY
                CASE WHEN DueAt IS NULL THEN 1 ELSE 0 END,
                DueAt,
                Priority DESC,
                SortOrder,
                CreatedAt;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tasks.Add(new MobileTask
            {
                Id = Guid.Parse(reader.GetString(0)),
                ProjectId = Guid.Parse(reader.GetString(1)),
                Title = reader.GetString(2),
                Notes = reader.GetString(3),
                Priority = (SyncTaskPriority)reader.GetInt32(4),
                DueAt = reader.IsDBNull(5) ? null : DateTimeOffset.Parse(reader.GetString(5)),
                UpdatedAt = DateTimeOffset.Parse(reader.GetString(6))
            });
        }

        return tasks;
    }

    public async Task SaveProjectAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        await InitializeAsync();

        var now = DateTimeOffset.UtcNow;
        var deviceId = (await GetSettingsAsync()).DeviceId;
        var sortOrder = (await GetProjectsAsync()).Count;

        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO Projects (Id, Name, Color, SortOrder, CreatedAt, UpdatedAt, DeletedAt, SyncRevision, UpdatedByDeviceId, Dirty)
            VALUES ($id, $name, '#3B82F6', $sortOrder, $createdAt, $updatedAt, NULL, 0, $deviceId, 1);
            """;
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("$name", name.Trim());
        command.Parameters.AddWithValue("$sortOrder", sortOrder);
        command.Parameters.AddWithValue("$createdAt", now.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
        command.Parameters.AddWithValue("$deviceId", deviceId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task SaveTaskAsync(MobileTask task)
    {
        if (string.IsNullOrWhiteSpace(task.Title))
        {
            return;
        }

        await InitializeAsync();

        var now = DateTimeOffset.UtcNow;
        var deviceId = (await GetSettingsAsync()).DeviceId;

        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO Tasks (Id, ProjectId, Title, Notes, Status, Priority, DueAt, CreatedAt, UpdatedAt, DeletedAt, SortOrder, SyncRevision, UpdatedByDeviceId, Dirty)
            VALUES ($id, $projectId, $title, $notes, 0, $priority, $dueAt, $createdAt, $updatedAt, NULL, $sortOrder, 0, $deviceId, 1)
            ON CONFLICT(Id) DO UPDATE SET
                ProjectId = excluded.ProjectId,
                Title = excluded.Title,
                Notes = excluded.Notes,
                Priority = excluded.Priority,
                DueAt = excluded.DueAt,
                UpdatedAt = excluded.UpdatedAt,
                DeletedAt = NULL,
                UpdatedByDeviceId = excluded.UpdatedByDeviceId,
                Dirty = 1;
            """;
        command.Parameters.AddWithValue("$id", task.Id.ToString());
        command.Parameters.AddWithValue("$projectId", task.ProjectId.ToString());
        command.Parameters.AddWithValue("$title", task.Title.Trim());
        command.Parameters.AddWithValue("$notes", task.Notes);
        command.Parameters.AddWithValue("$priority", (int)task.Priority);
        command.Parameters.AddWithValue("$dueAt", task.DueAt?.ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$createdAt", now.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
        command.Parameters.AddWithValue("$sortOrder", 0);
        command.Parameters.AddWithValue("$deviceId", deviceId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteTaskAsync(Guid taskId)
    {
        await InitializeAsync();

        var now = DateTimeOffset.UtcNow;
        var deviceId = (await GetSettingsAsync()).DeviceId;
        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE Tasks
            SET DeletedAt = $deletedAt,
                UpdatedAt = $updatedAt,
                UpdatedByDeviceId = $deviceId,
                Dirty = 1
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", taskId.ToString());
        command.Parameters.AddWithValue("$deletedAt", now.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
        command.Parameters.AddWithValue("$deviceId", deviceId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<SyncProjectDto>> GetDirtyProjectsAsync()
    {
        await InitializeAsync();

        var projects = new List<SyncProjectDto>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Name, Color, SortOrder, CreatedAt, UpdatedAt, DeletedAt, SyncRevision, UpdatedByDeviceId
            FROM Projects
            WHERE Dirty = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            projects.Add(ReadProject(reader));
        }

        return projects;
    }

    public async Task<IReadOnlyList<SyncTaskDto>> GetDirtyTasksAsync()
    {
        await InitializeAsync();

        var tasks = new List<SyncTaskDto>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, ProjectId, Title, Notes, Status, Priority, DueAt, CreatedAt, UpdatedAt, DeletedAt, SortOrder, SyncRevision, UpdatedByDeviceId
            FROM Tasks
            WHERE Dirty = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tasks.Add(ReadTask(reader));
        }

        return tasks;
    }

    public async Task ApplyRemoteChangesAsync(SyncExchangeResponse response)
    {
        await InitializeAsync();

        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        foreach (var project in response.Projects)
        {
            var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText =
                """
                INSERT INTO Projects (Id, Name, Color, SortOrder, CreatedAt, UpdatedAt, DeletedAt, SyncRevision, UpdatedByDeviceId, Dirty)
                VALUES ($id, $name, $color, $sortOrder, $createdAt, $updatedAt, $deletedAt, $syncRevision, $updatedByDeviceId, 0)
                ON CONFLICT(Id) DO UPDATE SET
                    Name = excluded.Name,
                    Color = excluded.Color,
                    SortOrder = excluded.SortOrder,
                    UpdatedAt = excluded.UpdatedAt,
                    DeletedAt = excluded.DeletedAt,
                    SyncRevision = excluded.SyncRevision,
                    UpdatedByDeviceId = excluded.UpdatedByDeviceId,
                    Dirty = 0;
                """;
            command.Parameters.AddWithValue("$id", project.Id.ToString());
            command.Parameters.AddWithValue("$name", project.Name);
            command.Parameters.AddWithValue("$color", project.Color);
            command.Parameters.AddWithValue("$sortOrder", project.SortOrder);
            command.Parameters.AddWithValue("$createdAt", project.CreatedAt.ToString("O"));
            command.Parameters.AddWithValue("$updatedAt", project.UpdatedAt.ToString("O"));
            command.Parameters.AddWithValue("$deletedAt", project.DeletedAt?.ToString("O") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$syncRevision", project.SyncRevision);
            command.Parameters.AddWithValue("$updatedByDeviceId", project.UpdatedByDeviceId);
            await command.ExecuteNonQueryAsync();
        }

        foreach (var task in response.Tasks)
        {
            var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText =
                """
                INSERT INTO Tasks (Id, ProjectId, Title, Notes, Status, Priority, DueAt, CreatedAt, UpdatedAt, DeletedAt, SortOrder, SyncRevision, UpdatedByDeviceId, Dirty)
                VALUES ($id, $projectId, $title, $notes, $status, $priority, $dueAt, $createdAt, $updatedAt, $deletedAt, $sortOrder, $syncRevision, $updatedByDeviceId, 0)
                ON CONFLICT(Id) DO UPDATE SET
                    ProjectId = excluded.ProjectId,
                    Title = excluded.Title,
                    Notes = excluded.Notes,
                    Status = excluded.Status,
                    Priority = excluded.Priority,
                    DueAt = excluded.DueAt,
                    UpdatedAt = excluded.UpdatedAt,
                    DeletedAt = excluded.DeletedAt,
                    SortOrder = excluded.SortOrder,
                    SyncRevision = excluded.SyncRevision,
                    UpdatedByDeviceId = excluded.UpdatedByDeviceId,
                    Dirty = 0;
                """;
            command.Parameters.AddWithValue("$id", task.Id.ToString());
            command.Parameters.AddWithValue("$projectId", task.ProjectId.ToString());
            command.Parameters.AddWithValue("$title", task.Title);
            command.Parameters.AddWithValue("$notes", task.Notes);
            command.Parameters.AddWithValue("$status", (int)task.Status);
            command.Parameters.AddWithValue("$priority", (int)task.Priority);
            command.Parameters.AddWithValue("$dueAt", task.DueAt?.ToString("O") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$createdAt", task.CreatedAt.ToString("O"));
            command.Parameters.AddWithValue("$updatedAt", task.UpdatedAt.ToString("O"));
            command.Parameters.AddWithValue("$deletedAt", task.DeletedAt?.ToString("O") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$sortOrder", task.SortOrder);
            command.Parameters.AddWithValue("$syncRevision", task.SyncRevision);
            command.Parameters.AddWithValue("$updatedByDeviceId", task.UpdatedByDeviceId);
            await command.ExecuteNonQueryAsync();
        }

        var markProjectsClean = connection.CreateCommand();
        markProjectsClean.Transaction = (SqliteTransaction)transaction;
        markProjectsClean.CommandText = "UPDATE Projects SET Dirty = 0 WHERE Dirty = 1;";
        await markProjectsClean.ExecuteNonQueryAsync();

        var markTasksClean = connection.CreateCommand();
        markTasksClean.Transaction = (SqliteTransaction)transaction;
        markTasksClean.CommandText = "UPDATE Tasks SET Dirty = 0 WHERE Dirty = 1;";
        await markTasksClean.ExecuteNonQueryAsync();

        await transaction.CommitAsync();

        var settings = await GetSettingsAsync();
        settings.KnownServerRevision = response.CurrentRevision;
        await SaveSettingsAsync(settings);
    }

    private SqliteConnection CreateConnection()
    {
        return new SqliteConnection($"Data Source={_databasePath}");
    }

    private static async Task EnsureSettingsAsync(SqliteConnection connection)
    {
        var exists = connection.CreateCommand();
        exists.CommandText = "SELECT COUNT(*) FROM MobileSettings WHERE Id = 1;";
        if (Convert.ToInt32(await exists.ExecuteScalarAsync()) > 0)
        {
            return;
        }

        var insert = connection.CreateCommand();
        insert.CommandText =
            """
            INSERT INTO MobileSettings (Id, DeviceId, DeviceName, Host, Port, DesktopDeviceId, DeviceSecret, CertificateFingerprint, KnownServerRevision)
            VALUES (1, $deviceId, $deviceName, '', 0, '', '', '', 0);
            """;
        insert.Parameters.AddWithValue("$deviceId", Guid.NewGuid().ToString("N"));
        insert.Parameters.AddWithValue("$deviceName", DeviceInfo.Current.Name);
        await insert.ExecuteNonQueryAsync();
    }

    private static async Task EnsureInboxAsync(SqliteConnection connection)
    {
        var exists = connection.CreateCommand();
        exists.CommandText = "SELECT COUNT(*) FROM Projects;";
        if (Convert.ToInt32(await exists.ExecuteScalarAsync()) > 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow.ToString("O");
        var insert = connection.CreateCommand();
        insert.CommandText =
            """
            INSERT INTO Projects (Id, Name, Color, SortOrder, CreatedAt, UpdatedAt, DeletedAt, SyncRevision, UpdatedByDeviceId, Dirty)
            VALUES ($id, 'Inbox', '#3B82F6', 0, $createdAt, $updatedAt, NULL, 0, '', 1);
            """;
        insert.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        insert.Parameters.AddWithValue("$createdAt", now);
        insert.Parameters.AddWithValue("$updatedAt", now);
        await insert.ExecuteNonQueryAsync();
    }

    private static SyncProjectDto ReadProject(SqliteDataReader reader)
    {
        return new SyncProjectDto
        {
            Id = Guid.Parse(reader.GetString(0)),
            Name = reader.GetString(1),
            Color = reader.GetString(2),
            SortOrder = reader.GetInt32(3),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(4)),
            UpdatedAt = DateTimeOffset.Parse(reader.GetString(5)),
            DeletedAt = reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6)),
            SyncRevision = reader.GetInt64(7),
            UpdatedByDeviceId = reader.GetString(8)
        };
    }

    private static SyncTaskDto ReadTask(SqliteDataReader reader)
    {
        return new SyncTaskDto
        {
            Id = Guid.Parse(reader.GetString(0)),
            ProjectId = Guid.Parse(reader.GetString(1)),
            Title = reader.GetString(2),
            Notes = reader.GetString(3),
            Status = (SyncTaskStatus)reader.GetInt32(4),
            Priority = (SyncTaskPriority)reader.GetInt32(5),
            DueAt = reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6)),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(7)),
            UpdatedAt = DateTimeOffset.Parse(reader.GetString(8)),
            DeletedAt = reader.IsDBNull(9) ? null : DateTimeOffset.Parse(reader.GetString(9)),
            SortOrder = reader.GetInt32(10),
            SyncRevision = reader.GetInt64(11),
            UpdatedByDeviceId = reader.GetString(12)
        };
    }
}
