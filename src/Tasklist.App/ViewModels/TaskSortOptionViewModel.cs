using Tasklist.App.Models;

namespace Tasklist.App.ViewModels;

public sealed class TaskSortOptionViewModel
{
    public TaskSortOptionViewModel(TaskSortMode value, string label)
    {
        Value = value;
        Label = label;
    }

    public TaskSortMode Value { get; }

    public string Label { get; }
}
