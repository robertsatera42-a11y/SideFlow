namespace Tasklist.Sync;

public sealed class SyncProjectDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#3B82F6";
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public long SyncRevision { get; set; }
    public string UpdatedByDeviceId { get; set; } = string.Empty;
}

public sealed class SyncTaskDto
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public SyncTaskStatus Status { get; set; } = SyncTaskStatus.Active;
    public SyncTaskPriority Priority { get; set; } = SyncTaskPriority.Medium;
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public int SortOrder { get; set; }
    public long SyncRevision { get; set; }
    public string UpdatedByDeviceId { get; set; } = string.Empty;
}
