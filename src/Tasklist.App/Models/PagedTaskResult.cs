namespace Tasklist.App.Models;

public sealed class PagedTaskResult
{
    public IReadOnlyList<GlobalTasklistItem> Items { get; init; } = Array.Empty<GlobalTasklistItem>();

    public int Page { get; init; } = 1;

    public int Limit { get; init; }

    public int TotalCount { get; init; }

    public int TotalPages { get; init; } = 1;
}
