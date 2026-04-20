using Tasklist.App.Models;

namespace Tasklist.App.ViewModels;

public sealed class PriorityOptionViewModel
{
    public PriorityOptionViewModel(TaskPriority value, string label)
    {
        Value = value;
        Label = label;
    }

    public TaskPriority Value { get; }

    public string Label { get; }
}
