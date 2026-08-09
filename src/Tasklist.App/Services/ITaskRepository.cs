using Tasklist.App.Models;

namespace Tasklist.App.Services;

public interface ITaskRepository
{
    Task<IReadOnlyList<Project>> GetProjectsAsync();
    Task<Project> SaveProjectAsync(Project project);
    Task<PagedTaskResult> GetPagedTasksAsync(
        int page,
        int limit,
        TaskSortMode sortMode,
        TaskSortDirection sortDirection = TaskSortDirection.Ascending);
    Task<GlobalTasklistItem?> GetTaskAsync(Guid taskId);
    Task<GlobalTasklistItem> SaveTaskAsync(GlobalTasklistItem task);
    Task DeleteTaskAsync(Guid taskId);
}
