using Tasklist.Sync;

namespace Tasklist.Mobile.Models;

public sealed class MobileTask
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public SyncTaskPriority Priority { get; set; } = SyncTaskPriority.Medium;
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public string Summary => DueAt is null
        ? $"{Priority}"
        : $"{Priority} · due {DueAt.Value.LocalDateTime:d}";
}
