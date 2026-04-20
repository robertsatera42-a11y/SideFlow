using Tasklist.App.Infrastructure;
using Tasklist.App.Models;
using Tasklist.App.Services;

namespace Tasklist.App.ViewModels;

public sealed class EdgeBarViewModel : ObservableObject
{
    private readonly ITaskRepository _taskRepository;
    private readonly IAppEventHub _eventHub;
    private int _activeTaskCount;
    private int _projectCount;
    private bool _isPanelOpen;

    public EdgeBarViewModel(ITaskRepository taskRepository, IAppEventHub eventHub)
    {
        _taskRepository = taskRepository;
        _eventHub = eventHub;
        _eventHub.TasksChanged += async (_, _) => await RefreshAsync();
    }

    public int ActiveTaskCount
    {
        get => _activeTaskCount;
        private set
        {
            if (SetProperty(ref _activeTaskCount, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public int ProjectCount
    {
        get => _projectCount;
        private set
        {
            if (SetProperty(ref _projectCount, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public bool IsPanelOpen
    {
        get => _isPanelOpen;
        set => SetProperty(ref _isPanelOpen, value);
    }

    public string Summary => $"{ActiveTaskCount} active / {ProjectCount} projects";

    public async Task RefreshAsync()
    {
        var tasks = await _taskRepository.GetPagedTasksAsync(page: 1, limit: 1, TaskSortMode.Deadline);
        var projects = await _taskRepository.GetProjectsAsync();

        ActiveTaskCount = tasks.TotalCount;
        ProjectCount = projects.Count;
    }
}
