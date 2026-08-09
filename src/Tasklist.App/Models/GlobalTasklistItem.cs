namespace Tasklist.App.Models;

public sealed class GlobalTasklistItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string ProjectColor { get; set; } = "#3B82F6";
    public string Title { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public TaskStatus Status { get; set; } = TaskStatus.Active;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public DateTimeOffset? DueAt { get; set; }
    public string? Deadline
    {
        get => TaskDeadline.ToIsoDateString(DueAt);
        set
        {
            if (!TaskDeadline.TryParse(value, out var dueAt))
            {
                throw new FormatException("Deadline must be a valid ISO date string.");
            }

            DueAt = dueAt;
        }
    }
    public string PriorityValue
    {
        get => Priority.ToString().ToLowerInvariant();
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                Priority = TaskPriority.Medium;
                return;
            }

            if (!Enum.TryParse<TaskPriority>(value, ignoreCase: true, out var priority))
            {
                throw new FormatException("Priority must be one of low, medium, or high.");
            }

            Priority = priority;
        }
    }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
    public int SortOrder { get; set; }
    public long SyncRevision { get; set; }
    public string UpdatedByDeviceId { get; set; } = string.Empty;
}
