namespace Tasklist.Sync;

public static class SyncConflictResolver
{
    public static bool IncomingProjectWins(SyncProjectDto incoming, SyncProjectDto? existing)
    {
        return existing is null || GetChangedAt(incoming) > GetChangedAt(existing);
    }

    public static bool IncomingTaskWins(SyncTaskDto incoming, SyncTaskDto? existing)
    {
        return existing is null || GetChangedAt(incoming) > GetChangedAt(existing);
    }

    public static DateTimeOffset GetChangedAt(SyncProjectDto project)
    {
        return project.DeletedAt ?? project.UpdatedAt;
    }

    public static DateTimeOffset GetChangedAt(SyncTaskDto task)
    {
        return task.DeletedAt ?? task.UpdatedAt;
    }
}
