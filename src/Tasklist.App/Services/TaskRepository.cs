using Microsoft.Data.Sqlite;
using Tasklist.App.Models;
using Tasklist.App.Services.Sync;

namespace Tasklist.App.Services;

public sealed class TaskRepository : ITaskRepository
{
    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly IAppEventHub _eventHub;
    private readonly SyncStateService _syncState;

    public TaskRepository(
        ISqliteConnectionFactory connectionFactory,
        IAppEventHub eventHub,
        SyncStateService syncState)
    {
        _connectionFactory = connectionFactory;
        _eventHub = eventHub;
        _syncState = syncState;
    }

    public async Task<IReadOnlyList<Project>> GetProjectsAsync()
    {
        var items = new List<Project>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Name, Color, SortOrder, CreatedAt, COALESCE(UpdatedAt, CreatedAt), DeletedAt, SyncRevision, UpdatedByDeviceId
            FROM Projects
            WHERE DeletedAt IS NULL
            ORDER BY SortOrder, Name;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new Project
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
            });
        }

        return items;
    }

    public async Task<Project> SaveProjectAsync(Project project)
    {
        if (string.IsNullOrWhiteSpace(project.Name))
        {
            throw new InvalidOperationException("Project name is required.");
        }

        project.Name = project.Name.Trim();
        project.UpdatedAt = DateTimeOffset.UtcNow;
        project.CreatedAt = project.CreatedAt == default ? project.UpdatedAt : project.CreatedAt;
        project.DeletedAt = null;
        project.SyncRevision = await _syncState.GetNextRevisionAsync();
        project.UpdatedByDeviceId = await _syncState.GetLocalDeviceIdAsync();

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
        _eventHub.PublishTasksChanged();

        return project;
    }

    public async Task<PagedTaskResult> GetPagedTasksAsync(
        int page,
        int limit,
        TaskSortMode sortMode,
        TaskSortDirection sortDirection = TaskSortDirection.Ascending)
    {
        var sanitizedLimit = Math.Clamp(limit, 1, 100);
        var sanitizedPage = Math.Max(1, page);
        var items = new List<GlobalTasklistItem>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var countCommand = connection.CreateCommand();
        countCommand.CommandText =
            """
            SELECT COUNT(*)
            FROM Tasks
            WHERE Status = $status AND DeletedAt IS NULL;
            """;
        countCommand.Parameters.AddWithValue("$status", (int)TaskItemStatus.Active);

        var totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync());
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)sanitizedLimit));
        sanitizedPage = Math.Min(sanitizedPage, totalPages);

        var command = connection.CreateCommand();
        var orderByClause = (sortMode, sortDirection) switch
        {
            (TaskSortMode.Priority, TaskSortDirection.Ascending) =>
                """
                ORDER BY
                    t.Priority ASC,
                    CASE WHEN t.DueAt IS NULL THEN 1 ELSE 0 END,
                    t.DueAt,
                    p.SortOrder,
                    p.Name,
                    t.SortOrder,
                    t.CreatedAt
                """,
            (TaskSortMode.Priority, _) =>
                """
                ORDER BY
                    t.Priority DESC,
                    CASE WHEN t.DueAt IS NULL THEN 1 ELSE 0 END,
                    t.DueAt,
                    p.SortOrder,
                    p.Name,
                    t.SortOrder,
                    t.CreatedAt
                """,
            (_, TaskSortDirection.Descending) =>
                """
                ORDER BY
                    CASE WHEN t.DueAt IS NULL THEN 1 ELSE 0 END,
                    t.DueAt DESC,
                    t.Priority DESC,
                    p.SortOrder,
                    p.Name,
                    t.SortOrder,
                    t.CreatedAt
                """,
            _ =>
                """
                ORDER BY
                    CASE WHEN t.DueAt IS NULL THEN 1 ELSE 0 END,
                    t.DueAt,
                    t.Priority DESC,
                    p.SortOrder,
                    p.Name,
                    t.SortOrder,
                    t.CreatedAt
                """
        };
        command.CommandText =
            $"""
            SELECT
                t.Id,
                t.ProjectId,
                p.Name,
                p.Color,
                t.Title,
                t.Notes,
                t.Status,
                t.Priority,
                t.DueAt,
                t.CreatedAt,
                t.UpdatedAt,
                t.DeletedAt,
                t.SortOrder,
                t.SyncRevision,
                t.UpdatedByDeviceId
            FROM Tasks t
            INNER JOIN Projects p ON p.Id = t.ProjectId
            WHERE t.Status = $status AND t.DeletedAt IS NULL AND p.DeletedAt IS NULL
            {orderByClause}
            LIMIT $limit OFFSET $offset;
            """;
        command.Parameters.AddWithValue("$status", (int)TaskItemStatus.Active);
        command.Parameters.AddWithValue("$limit", sanitizedLimit);
        command.Parameters.AddWithValue("$offset", (sanitizedPage - 1) * sanitizedLimit);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(ReadTask(reader));
        }

        return new PagedTaskResult
        {
            Items = items,
            Page = sanitizedPage,
            Limit = sanitizedLimit,
            TotalCount = totalCount,
            TotalPages = totalPages
        };
    }

    public async Task<GlobalTasklistItem?> GetTaskAsync(Guid taskId)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                t.Id,
                t.ProjectId,
                p.Name,
                p.Color,
                t.Title,
                t.Notes,
                t.Status,
                t.Priority,
                t.DueAt,
                t.CreatedAt,
                t.UpdatedAt,
                t.DeletedAt,
                t.SortOrder,
                t.SyncRevision,
                t.UpdatedByDeviceId
            FROM Tasks t
            INNER JOIN Projects p ON p.Id = t.ProjectId
            WHERE t.Id = $id AND t.DeletedAt IS NULL AND p.DeletedAt IS NULL;
            """;
        command.Parameters.AddWithValue("$id", taskId.ToString());

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadTask(reader) : null;
    }

    public async Task<GlobalTasklistItem> SaveTaskAsync(GlobalTasklistItem task)
    {
        if (string.IsNullOrWhiteSpace(task.Title))
        {
            throw new InvalidOperationException("Task title is required.");
        }

        task.Title = task.Title.Trim();
        task.Status = TaskItemStatus.Active;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        task.CreatedAt = task.CreatedAt == default ? task.UpdatedAt : task.CreatedAt;
        task.DeletedAt = null;
        task.SyncRevision = await _syncState.GetNextRevisionAsync();
        task.UpdatedByDeviceId = await _syncState.GetLocalDeviceIdAsync();

        if (task.SortOrder == 0)
        {
            task.SortOrder = await GetNextSortOrderAsync(task.ProjectId);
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
        _eventHub.PublishTasksChanged();

        return (await GetTaskAsync(task.Id))!;
    }

    public async Task DeleteTaskAsync(Guid taskId)
    {
        var updatedAt = DateTimeOffset.UtcNow;
        var revision = await _syncState.GetNextRevisionAsync();
        var deviceId = await _syncState.GetLocalDeviceIdAsync();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE Tasks
            SET DeletedAt = $deletedAt,
                UpdatedAt = $updatedAt,
                SyncRevision = $syncRevision,
                UpdatedByDeviceId = $updatedByDeviceId
            WHERE Id = $id AND DeletedAt IS NULL;
            """;
        command.Parameters.AddWithValue("$id", taskId.ToString());
        command.Parameters.AddWithValue("$deletedAt", updatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", updatedAt.ToString("O"));
        command.Parameters.AddWithValue("$syncRevision", revision);
        command.Parameters.AddWithValue("$updatedByDeviceId", deviceId);
        await command.ExecuteNonQueryAsync();

        _eventHub.PublishTasksChanged();
    }

    private async Task<int> GetNextSortOrderAsync(Guid projectId)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT COALESCE(MAX(SortOrder), 0) + 1
            FROM Tasks
            WHERE ProjectId = $projectId AND DeletedAt IS NULL;
            """;
        command.Parameters.AddWithValue("$projectId", projectId.ToString());

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static GlobalTasklistItem ReadTask(SqliteDataReader reader)
    {
        return new GlobalTasklistItem
        {
            Id = Guid.Parse(reader.GetString(0)),
            ProjectId = Guid.Parse(reader.GetString(1)),
            ProjectName = reader.GetString(2),
            ProjectColor = reader.GetString(3),
            Title = reader.GetString(4),
            Notes = reader.GetString(5),
            Status = (TaskItemStatus)reader.GetInt32(6),
            Priority = (TaskPriority)reader.GetInt32(7),
            DueAt = reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8)),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(9)),
            UpdatedAt = DateTimeOffset.Parse(reader.GetString(10)),
            DeletedAt = reader.IsDBNull(11) ? null : DateTimeOffset.Parse(reader.GetString(11)),
            SortOrder = reader.GetInt32(12),
            SyncRevision = reader.GetInt64(13),
            UpdatedByDeviceId = reader.GetString(14)
        };
    }
}
