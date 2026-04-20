using System.Globalization;
using Tasklist.App.Infrastructure;
using Tasklist.App.Models;

namespace Tasklist.App.ViewModels;

public sealed class TaskItemViewModel : ObservableObject
{
    private readonly GlobalTasklistItem _model;
    private bool _isMarkedForRemoval;
    private bool _isSelected;

    public TaskItemViewModel(GlobalTasklistItem model)
    {
        _model = model;
    }

    public Guid Id => _model.Id;

    public Guid ProjectId => _model.ProjectId;

    public string ProjectName => _model.ProjectName;

    public string ProjectColor => _model.ProjectColor;

    public string Title => _model.Title;

    public string Notes => _model.Notes;

    public TaskItemStatus Status => _model.Status;

    public TaskPriority Priority => _model.Priority;

    public DateTimeOffset? DueAt => _model.DueAt;

    public string? Deadline => _model.Deadline;

    public string PriorityValue => _model.PriorityValue;

    public int SortOrder => _model.SortOrder;

    public bool HasDeadline => DueAt is not null;

    public string DeadlineLabel => DueAt?.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture) ?? string.Empty;

    public string PriorityColor => Priority switch
    {
        TaskPriority.High => "#EF4444",
        TaskPriority.Medium => "#FACC15",
        _ => "#22C55E"
    };

    public string PriorityLabel => Priority.ToString().ToLowerInvariant();

    public int PrioritySortWeight => (int)Priority;

    public bool IsDeadlineSoon
    {
        get
        {
            if (DueAt is not { } dueAt)
            {
                return false;
            }

            var now = DateTimeOffset.Now;
            return dueAt >= now && dueAt <= now.AddHours(24);
        }
    }

    public bool IsDeadlineOverdue
    {
        get
        {
            if (DueAt is not { } dueAt)
            {
                return false;
            }

            return dueAt < DateTimeOffset.Now;
        }
    }

    public bool IsMarkedForRemoval
    {
        get => _isMarkedForRemoval;
        set => SetProperty(ref _isMarkedForRemoval, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public GlobalTasklistItem ToModel()
    {
        return new GlobalTasklistItem
        {
            Id = _model.Id,
            ProjectId = _model.ProjectId,
            ProjectName = _model.ProjectName,
            ProjectColor = _model.ProjectColor,
            Title = _model.Title,
            Notes = _model.Notes,
            Status = _model.Status,
            Priority = _model.Priority,
            DueAt = _model.DueAt,
            CreatedAt = _model.CreatedAt,
            UpdatedAt = _model.UpdatedAt,
            SortOrder = _model.SortOrder
        };
    }
}
