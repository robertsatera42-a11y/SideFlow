namespace Tasklist.App.Models;

public enum EdgeSide
{
    Left = 0,
    Right = 1
}

public enum OpenMode
{
    Click = 0,
    Hover = 1
}

public enum TaskStatus
{
    Active = 0,
    Completed = 1
}

public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}

public enum TaskSortMode
{
    Priority = 0,
    Deadline = 1
}

public enum TaskSortDirection
{
    Ascending = 0,
    Descending = 1
}
