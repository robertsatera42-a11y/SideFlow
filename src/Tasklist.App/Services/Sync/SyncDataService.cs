using Microsoft.Data.Sqlite;
using Tasklist.App.Models;
using Tasklist.Sync;

namespace Tasklist.App.Services.Sync;

public sealed class SyncDataService
{
    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly IAppEventHub _eventHub;
    private readonly SyncStateService _syncState;

    public SyncDataService(
        ISqliteConnectionFactory connectionFactory,
        IAppEventHub eventHub,
        SyncStateService syncState)
    {
        _connectionFactory = connectionFactory;
        _eventHub = eventHub;
        _syncState = syncState;
    }

    public async Task<SyncExchangeResponse> ExchangeAsync(SyncExchangeRequest request)
    {
        foreach (var project in request.Projects)
        {
            await ApplyProjectAsync(project, request.DeviceId);
        }

        foreach (var task in request.Tasks)
        {
            await ApplyTaskAsync(task, request.DeviceId);
        }

        var response = await GetChangesSinceAsync(request.KnownServerRevision);
        await _syncState.TouchPeerAsync(request.DeviceId, response.CurrentRevision);
        _eventHub.PublishTasksChanged();

        return response;
    }

    public async Task<SyncExchangeResponse> GetChangesSinceAsync(long revision)
    {
        var response = new SyncExchangeResponse
        {
            CurrentRevision = await _syncState.GetCurrentRevisionAsync()
        };

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var projects = connection.CreateCommand();
        projects.CommandText =
            """
            SELECT Id, Name, Color, SortOrder, CreatedAt, COALESCE(UpdatedAt, CreatedAt), DeletedAt, SyncRevision, UpdatedByDeviceId
            FROM Projects
            WHERE SyncRevision > $revision
            ORDER BY SyncRevision, SortOrder, Name;
            """;
        projects.Parameters.AddWithValue("$revision", revision);

        await using (var reader = await projects.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                response.Projects.Add(ReadProject(reader));
            }
        }

        var tasks = connection.CreateCommand();
        tasks.CommandText =
            """
            SELECT Id, ProjectId, Title, Notes, Status, Priority, DueAt, CreatedAt, UpdatedAt, DeletedAt, SortOrder, SyncRevision, UpdatedByDeviceId
            FROM Tasks
            WHERE SyncRevision > $revision
            ORDER BY SyncRevision, SortOrder, CreatedAt;
            """;
        tasks.Parameters.AddWithValue("$revision", revision);

        await using (var reader = await tasks.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                response.Tasks.Add(ReadTask(reader));
            }
        }

        return response;
    }

    private async Task ApplyProjectAsync(SyncProjectDto incoming, string sourceDeviceId)
    {
        var existing = await GetProjectAsync(incoming.Id);
        if (!SyncConflictResolver.IncomingProjectWins(incoming, existing))
        {
            return;
        }

        incoming.SyncRevision = await _syncState.GetNextRevisionAsync();
        incoming.UpdatedByDeviceId = sourceDeviceId;
        if (incoming.CreatedAt == default)
        {
            incoming.CreatedAt = SyncConflictResolver.GetChangedAt(incoming);
        }

        if (incoming.UpdatedAt == default)
        {
            incoming.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO Projects (Id, Name, Color, SortOrder, CreatedAt, UpdatedAt, DeletedAt, SyncRevision, UpdatedByDeviceId)
            VALUES ($id, $name, $color, $sortOrder, $createdAt, $updatedAt, $deletedAt, $syncRevision, $updatedByDeviceId)
            ON CONFLICT(Id) DO UPDATE SET
                Name = excluded.Name,
                Color = excluded.Color,
                SortOrder = excluded.SortOrder,
                UpdatedAt = excluded.UpdatedAt,
                DeletedAt = excluded.DeletedAt,
                SyncRevision = excluded.SyncRevision,
                UpdatedByDeviceId = excluded.UpdatedByDeviceId;
            """;
        command.Parameters.AddWithValue("$id", incoming.Id.ToString());
        command.Parameters.AddWithValue("$name", incoming.Name.Trim());
        command.Parameters.AddWithValue("$color", incoming.Color);
        command.Parameters.AddWithValue("$sortOrder", incoming.SortOrder);
        command.Parameters.AddWithValue("$createdAt", incoming.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", incoming.UpdatedAt.ToString("O"));
        command.Parameters.AddWithValue("$deletedAt", incoming.DeletedAt?.ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$syncRevision", incoming.SyncRevision);
        command.Parameters.AddWithValue("$updatedByDeviceId", incoming.UpdatedByDeviceId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task ApplyTaskAsync(SyncTaskDto incoming, string sourceDeviceId)
    {
        await EnsureProjectExistsAsync(incoming.ProjectId, sourceDeviceId);

        var existing = await GetTaskAsync(incoming.Id);
        if (!SyncConflictResolver.IncomingTaskWins(incoming, existing))
        {
            return;
        }

        incoming.SyncRevision = await _syncState.GetNextRevisionAsync();
        incoming.UpdatedByDeviceId = sourceDeviceId;
        if (incoming.CreatedAt == default)
        {
            incoming.CreatedAt = SyncConflictResolver.GetChangedAt(incoming);
        }

        if (incoming.UpdatedAt == default)
        {
            incoming.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO Tasks (Id, ProjectId, Title, Notes, Status, Priority, DueAt, CreatedAt, UpdatedAt, DeletedAt, SortOrder, SyncRevision, UpdatedByDeviceId)
            VALUES ($id, $projectId, $title, $notes, $status, $priority, $dueAt, $createdAt, $updatedAt, $deletedAt, $sortOrder, $syncRevision, $updatedByDeviceId)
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
                UpdatedByDeviceId = excluded.UpdatedByDeviceId;
            """;
        command.Parameters.AddWithValue("$id", incoming.Id.ToString());
        command.Parameters.AddWithValue("$projectId", incoming.ProjectId.ToString());
        command.Parameters.AddWithValue("$title", incoming.Title.Trim());
        command.Parameters.AddWithValue("$notes", incoming.Notes);
        command.Parameters.AddWithValue("$status", (int)incoming.Status);
        command.Parameters.AddWithValue("$priority", (int)incoming.Priority);
        command.Parameters.AddWithValue("$dueAt", incoming.DueAt?.ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$createdAt", incoming.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", incoming.UpdatedAt.ToString("O"));
        command.Parameters.AddWithValue("$deletedAt", incoming.DeletedAt?.ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$sortOrder", incoming.SortOrder);
        command.Parameters.AddWithValue("$syncRevision", incoming.SyncRevision);
        command.Parameters.AddWithValue("$updatedByDeviceId", incoming.UpdatedByDeviceId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task EnsureProjectExistsAsync(Guid projectId, string sourceDeviceId)
    {
        if (await GetProjectAsync(projectId) is not null)
        {
            return;
        }

        await ApplyProjectAsync(new SyncProjectDto
        {
            Id = projectId,
            Name = "Mobile",
            Color = "#14B8A6",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UnixEpoch,
            SortOrder = 0,
            UpdatedByDeviceId = sourceDeviceId
        }, sourceDeviceId);
    }

    private async Task<SyncProjectDto?> GetProjectAsync(Guid id)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Name, Color, SortOrder, CreatedAt, COALESCE(UpdatedAt, CreatedAt), DeletedAt, SyncRevision, UpdatedByDeviceId
            FROM Projects
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadProject(reader) : null;
    }

    private async Task<SyncTaskDto?> GetTaskAsync(Guid id)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, ProjectId, Title, Notes, Status, Priority, DueAt, CreatedAt, UpdatedAt, DeletedAt, SortOrder, SyncRevision, UpdatedByDeviceId
            FROM Tasks
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadTask(reader) : null;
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
