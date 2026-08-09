using System.Collections.ObjectModel;
using Tasklist.App.Infrastructure;
using Tasklist.App.Models;
using Tasklist.App.Services;

namespace Tasklist.App.ViewModels;

public sealed class TaskPanelViewModel : ObservableObject
{
    private const int TasksPerPage = 4;

    private readonly ITaskRepository _taskRepository;
    private readonly IPluginCatalog _pluginCatalog;
    private readonly IAppEventHub _eventHub;
    private readonly INotificationService _notificationService;

    private ProjectOptionViewModel? _selectedProject;
    private TaskItemViewModel? _selectedTask;
    private PriorityOptionViewModel? _selectedNewTaskPriority;
    private string _newTaskTitle = string.Empty;
    private DateTime? _newTaskDeadline;
    private bool _isAddTaskOptionsOpen;
    private string _newProjectName = string.Empty;
    private string _editTitle = string.Empty;
    private string _editNotes = string.Empty;
    private TaskPriority _editPriority = TaskPriority.Medium;
    private DateTime? _editDueDate;
    private ProjectOptionViewModel? _editProject;
    private string _statusMessage = "Ready";
    private int _currentPage = 1;
    private int _totalPages = 1;
    private int _totalTaskCount;
    private TaskSortMode _selectedSortMode = TaskSortMode.Deadline;
    private bool _deadlineSortDescending;
    private bool _prioritySortDescending = true;

    public TaskPanelViewModel(
        ITaskRepository taskRepository,
        IPluginCatalog pluginCatalog,
        IAppEventHub eventHub,
        INotificationService notificationService)
    {
        _taskRepository = taskRepository;
        _pluginCatalog = pluginCatalog;
        _eventHub = eventHub;
        _notificationService = notificationService;

        PriorityOptions = new[]
        {
            new PriorityOptionViewModel(TaskPriority.Low, "low"),
            new PriorityOptionViewModel(TaskPriority.Medium, "medium"),
            new PriorityOptionViewModel(TaskPriority.High, "high")
        };

        _selectedNewTaskPriority = PriorityOptions.First(option => option.Value == TaskPriority.Medium);

        AddTaskCommand = new AsyncRelayCommand(AddTaskAsync, () => !string.IsNullOrWhiteSpace(NewTaskTitle) && SelectedProject is not null);
        AddProjectCommand = new AsyncRelayCommand(AddProjectAsync, () => !string.IsNullOrWhiteSpace(NewProjectName));
        SaveSelectedTaskCommand = new AsyncRelayCommand(SaveSelectedTaskAsync, () => SelectedTask is not null && !string.IsNullOrWhiteSpace(EditTitle));
        DeleteSelectedTaskCommand = new AsyncRelayCommand(DeleteSelectedTaskAsync, () => SelectedTask is not null);
        RemoveTaskCommand = new AsyncRelayCommand<TaskItemViewModel>(RemoveTaskAsync);
        PreviousPageCommand = new AsyncRelayCommand(GoToPreviousPageAsync, () => CanGoPrevious);
        NextPageCommand = new AsyncRelayCommand(GoToNextPageAsync, () => CanGoNext);
        SelectNewTaskPriorityCommand = new RelayCommand(SelectNewTaskPriority);
        ChangeSortCommand = new RelayCommand(ChangeSort);
        InvokeQuickActionCommand = new RelayCommand(action =>
        {
            if (action is QuickActionViewModel quickAction)
            {
                _eventHub.PublishQuickActionInvoked(quickAction.Model);
            }
        });

        _eventHub.TasksChanged += async (_, _) => await LoadAsync();
        _eventHub.PluginsChanged += async (_, _) => await LoadPluginsAsync();
        _eventHub.QuickActionRegistered += (_, action) => App.Current.Dispatcher.Invoke(() => RegisterQuickAction(action));
    }

    public ObservableCollection<ProjectOptionViewModel> Projects { get; } = new();

    public ObservableCollection<TaskItemViewModel> VisibleTasks { get; } = new();

    public ObservableCollection<QuickActionViewModel> QuickActions { get; } = new();

    public IReadOnlyList<PriorityOptionViewModel> PriorityOptions { get; }

    public ProjectOptionViewModel? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (SetProperty(ref _selectedProject, value))
            {
                ((AsyncRelayCommand)AddTaskCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public TaskItemViewModel? SelectedTask
    {
        get => _selectedTask;
        set
        {
            if (SetProperty(ref _selectedTask, value))
            {
                SyncSelectedTaskEditor();
                ((AsyncRelayCommand)SaveSelectedTaskCommand).RaiseCanExecuteChanged();
                ((AsyncRelayCommand)DeleteSelectedTaskCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string NewTaskTitle
    {
        get => _newTaskTitle;
        set
        {
            if (SetProperty(ref _newTaskTitle, value))
            {
                ((AsyncRelayCommand)AddTaskCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public DateTime? NewTaskDeadline
    {
        get => _newTaskDeadline;
        set => SetProperty(ref _newTaskDeadline, value);
    }

    public bool IsAddTaskOptionsOpen
    {
        get => _isAddTaskOptionsOpen;
        set => SetProperty(ref _isAddTaskOptionsOpen, value);
    }

    public PriorityOptionViewModel? SelectedNewTaskPriority
    {
        get => _selectedNewTaskPriority;
        set
        {
            if (SetProperty(ref _selectedNewTaskPriority, value))
            {
                NotifyNewTaskPrioritySelectionChanged();
            }
        }
    }

    public string NewProjectName
    {
        get => _newProjectName;
        set
        {
            if (SetProperty(ref _newProjectName, value))
            {
                ((AsyncRelayCommand)AddProjectCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string EditTitle
    {
        get => _editTitle;
        set
        {
            if (SetProperty(ref _editTitle, value))
            {
                ((AsyncRelayCommand)SaveSelectedTaskCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string EditNotes
    {
        get => _editNotes;
        set => SetProperty(ref _editNotes, value);
    }

    public TaskPriority EditPriority
    {
        get => _editPriority;
        set => SetProperty(ref _editPriority, value);
    }

    public DateTime? EditDueDate
    {
        get => _editDueDate;
        set => SetProperty(ref _editDueDate, value);
    }

    public ProjectOptionViewModel? EditProject
    {
        get => _editProject;
        set => SetProperty(ref _editProject, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public int CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                NotifyPagingStateChanged();
            }
        }
    }

    public int TotalPages
    {
        get => _totalPages;
        private set
        {
            if (SetProperty(ref _totalPages, value))
            {
                NotifyPagingStateChanged();
            }
        }
    }

    public int TotalTaskCount
    {
        get => _totalTaskCount;
        private set => SetProperty(ref _totalTaskCount, value);
    }

    public bool IsLowPrioritySelected => SelectedNewTaskPriority?.Value == TaskPriority.Low;

    public bool IsMediumPrioritySelected => SelectedNewTaskPriority?.Value == TaskPriority.Medium;

    public bool IsHighPrioritySelected => SelectedNewTaskPriority?.Value == TaskPriority.High;

    public bool IsDeadlineSortSelected => _selectedSortMode == TaskSortMode.Deadline;

    public bool IsPrioritySortSelected => _selectedSortMode == TaskSortMode.Priority;

    public string DeadlineSortLabel => BuildSortLabel("Deadline", !_deadlineSortDescending ? "\u2191" : "\u2193", IsDeadlineSortSelected);

    public string PrioritySortLabel => BuildSortLabel("Priority", !_prioritySortDescending ? "\u2191" : "\u2193", IsPrioritySortSelected);

    public string PageIndicator => $"Page {CurrentPage} of {TotalPages}";

    public bool CanGoPrevious => CurrentPage > 1;

    public bool CanGoNext => CurrentPage < TotalPages;

    public AsyncRelayCommand AddTaskCommand { get; }

    public AsyncRelayCommand AddProjectCommand { get; }

    public AsyncRelayCommand SaveSelectedTaskCommand { get; }

    public AsyncRelayCommand DeleteSelectedTaskCommand { get; }

    public AsyncRelayCommand<TaskItemViewModel> RemoveTaskCommand { get; }

    public AsyncRelayCommand PreviousPageCommand { get; }

    public AsyncRelayCommand NextPageCommand { get; }

    public RelayCommand SelectNewTaskPriorityCommand { get; }

    public RelayCommand ChangeSortCommand { get; }

    public RelayCommand InvokeQuickActionCommand { get; }

    public async Task LoadAsync()
    {
        await LoadPageAsync(CurrentPage);
    }

    public async Task InitializeAsync()
    {
        await LoadAsync();
        await LoadPluginsAsync();
    }

    private async Task AddTaskAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        await _taskRepository.SaveTaskAsync(new GlobalTasklistItem
        {
            ProjectId = SelectedProject.Id,
            Title = NewTaskTitle,
            Notes = string.Empty,
            Priority = SelectedNewTaskPriority?.Value ?? TaskPriority.Medium,
            DueAt = NewTaskDeadline is null ? null : TaskDeadline.FromLocalDate(NewTaskDeadline.Value),
            Status = TaskItemStatus.Active
        });

        NewTaskTitle = string.Empty;
        NewTaskDeadline = null;
        SelectedNewTaskPriority = PriorityOptions.First(option => option.Value == TaskPriority.Medium);
        IsAddTaskOptionsOpen = false;
        StatusMessage = "Task created";
        await LoadPageAsync(CurrentPage);
    }

    private async Task AddProjectAsync()
    {
        var sortOrder = Projects.Count == 0 ? 0 : Projects.Max(project => project.SortOrder) + 1;
        var project = await _taskRepository.SaveProjectAsync(new Project
        {
            Name = NewProjectName,
            Color = GenerateProjectColor(sortOrder),
            SortOrder = sortOrder
        });

        NewProjectName = string.Empty;
        StatusMessage = "Project created";
        await LoadAsync();
        SelectedProject = Projects.FirstOrDefault(item => item.Id == project.Id);
    }

    private async Task SaveSelectedTaskAsync()
    {
        if (SelectedTask is null || EditProject is null)
        {
            return;
        }

        var existing = SelectedTask.ToModel();
        existing.Title = EditTitle;
        existing.Notes = EditNotes;
        existing.Priority = EditPriority;
        existing.DueAt = EditDueDate is null
            ? null
            : TaskDeadline.FromLocalDate(EditDueDate.Value);

        if (existing.ProjectId != EditProject.Id)
        {
            existing.ProjectId = EditProject.Id;
            existing.SortOrder = 0;
        }

        await _taskRepository.SaveTaskAsync(existing);
        StatusMessage = "Task updated";
        await LoadPageAsync(CurrentPage);
    }

    private async Task DeleteSelectedTaskAsync()
    {
        if (SelectedTask is null)
        {
            return;
        }

        await DeleteTaskAsync(SelectedTask, revertCheckboxOnFailure: false);
    }

    private async Task RemoveTaskAsync(TaskItemViewModel? task)
    {
        if (task is null || !task.IsMarkedForRemoval)
        {
            return;
        }

        await DeleteTaskAsync(task, revertCheckboxOnFailure: true);
    }

    private async Task DeleteTaskAsync(TaskItemViewModel task, bool revertCheckboxOnFailure)
    {
        try
        {
            await _taskRepository.DeleteTaskAsync(task.Id);
            ApplyLocalDeletion(task);
            _notificationService.ShowNotification(AppIdentity.Name, "Task removed");
            StatusMessage = "Task removed";

            var targetPage = VisibleTasks.Count == 0 && CurrentPage > 1
                ? CurrentPage - 1
                : CurrentPage;

            await LoadPageAsync(targetPage);
        }
        catch (Exception exception)
        {
            if (revertCheckboxOnFailure)
            {
                task.IsMarkedForRemoval = false;
            }

            _notificationService.ShowNotification(AppIdentity.Name, $"Task removal failed: {exception.Message}");
            StatusMessage = "Task removal failed";
        }
    }

    private async Task GoToPreviousPageAsync()
    {
        if (!CanGoPrevious)
        {
            return;
        }

        await LoadPageAsync(CurrentPage - 1);
    }

    private async Task GoToNextPageAsync()
    {
        if (!CanGoNext)
        {
            return;
        }

        await LoadPageAsync(CurrentPage + 1);
    }

    private async Task LoadPluginsAsync()
    {
        var installed = await _pluginCatalog.GetInstalledPluginsAsync();
        StatusMessage = $"{installed.Count} plugin(s) installed";
    }

    private async Task LoadPageAsync(int page)
    {
        var selectedProjectId = SelectedProject?.Id;
        var selectedTaskId = SelectedTask?.Id;
        var projects = (await _taskRepository.GetProjectsAsync())
            .OrderBy(project => project.SortOrder)
            .ThenBy(project => project.Name)
            .Select(project => new ProjectOptionViewModel(project))
            .ToList();

        var pagedTasks = await _taskRepository.GetPagedTasksAsync(
            page,
            TasksPerPage,
            _selectedSortMode,
            GetSelectedSortDirection());

        App.Current.Dispatcher.Invoke(() =>
        {
            Projects.Clear();
            foreach (var project in projects)
            {
                Projects.Add(project);
            }

            SelectedProject = Projects.FirstOrDefault(project => project.Id == selectedProjectId)
                ?? Projects.FirstOrDefault();

            VisibleTasks.Clear();
            foreach (var item in pagedTasks.Items.Select(task => new TaskItemViewModel(task)))
            {
                VisibleTasks.Add(item);
            }

            TotalTaskCount = pagedTasks.TotalCount;
            TotalPages = pagedTasks.TotalPages;
            CurrentPage = pagedTasks.Page;

            SelectedTask = VisibleTasks.FirstOrDefault(task => task.Id == selectedTaskId)
                ?? VisibleTasks.FirstOrDefault();

            EditProject = Projects.FirstOrDefault(project => project.Id == EditProject?.Id)
                ?? Projects.FirstOrDefault(project => project.Id == SelectedTask?.ProjectId)
                ?? SelectedProject;
        });

        StatusMessage = pagedTasks.TotalCount == 0 ? "No tasks" : $"{pagedTasks.TotalCount} tasks loaded";
    }

    private void QueuePageReload(int page)
    {
        _ = ReloadPageSafelyAsync(page);
    }

    private async Task ReloadPageSafelyAsync(int page)
    {
        try
        {
            await LoadPageAsync(page);
        }
        catch (Exception exception)
        {
            _notificationService.ShowNotification(AppIdentity.Name, $"Task load failed: {exception.Message}");
            StatusMessage = "Task load failed";
        }
    }

    private void RegisterQuickAction(QuickAction action)
    {
        var existing = QuickActions.FirstOrDefault(item => item.Model.Id == action.Id);
        if (existing is not null)
        {
            QuickActions.Remove(existing);
        }

        QuickActions.Add(new QuickActionViewModel(action));
    }

    private void SelectNewTaskPriority(object? parameter)
    {
        if (parameter is not string priorityName
            || !Enum.TryParse<TaskPriority>(priorityName, ignoreCase: true, out var priority))
        {
            return;
        }

        SelectedNewTaskPriority = PriorityOptions.FirstOrDefault(option => option.Value == priority)
            ?? SelectedNewTaskPriority;
    }

    private void ChangeSort(object? parameter)
    {
        if (parameter is not string sortModeName
            || !Enum.TryParse<TaskSortMode>(sortModeName, ignoreCase: true, out var sortMode))
        {
            return;
        }

        if (_selectedSortMode == sortMode)
        {
            switch (sortMode)
            {
                case TaskSortMode.Priority:
                    _prioritySortDescending = !_prioritySortDescending;
                    break;
                default:
                    _deadlineSortDescending = !_deadlineSortDescending;
                    break;
            }
        }
        else
        {
            _selectedSortMode = sortMode;
        }

        NotifySortStateChanged();
        QueuePageReload(1);
    }

    private void SyncSelectedTaskEditor()
    {
        if (SelectedTask is null)
        {
            EditTitle = string.Empty;
            EditNotes = string.Empty;
            EditPriority = TaskPriority.Medium;
            EditDueDate = null;
            EditProject = SelectedProject;
            return;
        }

        EditTitle = SelectedTask.Title;
        EditNotes = SelectedTask.Notes;
        EditPriority = SelectedTask.Priority;
        EditDueDate = SelectedTask.DueAt?.LocalDateTime.Date;
        EditProject = Projects.FirstOrDefault(project => project.Id == SelectedTask.ProjectId);
    }

    private void ApplyLocalDeletion(TaskItemViewModel task)
    {
        if (!VisibleTasks.Remove(task))
        {
            return;
        }

        TotalTaskCount = Math.Max(0, TotalTaskCount - 1);
        TotalPages = Math.Max(1, (int)Math.Ceiling(TotalTaskCount / (double)TasksPerPage));
        CurrentPage = Math.Min(CurrentPage, TotalPages);

        if (SelectedTask?.Id == task.Id)
        {
            SelectedTask = VisibleTasks.FirstOrDefault();
        }
    }

    private void NotifyPagingStateChanged()
    {
        OnPropertyChanged(nameof(PageIndicator));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        ((AsyncRelayCommand)PreviousPageCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)NextPageCommand).RaiseCanExecuteChanged();
    }

    private void NotifyNewTaskPrioritySelectionChanged()
    {
        OnPropertyChanged(nameof(IsLowPrioritySelected));
        OnPropertyChanged(nameof(IsMediumPrioritySelected));
        OnPropertyChanged(nameof(IsHighPrioritySelected));
    }

    private void NotifySortStateChanged()
    {
        OnPropertyChanged(nameof(IsDeadlineSortSelected));
        OnPropertyChanged(nameof(IsPrioritySortSelected));
        OnPropertyChanged(nameof(DeadlineSortLabel));
        OnPropertyChanged(nameof(PrioritySortLabel));
    }

    private TaskSortDirection GetSelectedSortDirection()
    {
        return _selectedSortMode switch
        {
            TaskSortMode.Priority => _prioritySortDescending ? TaskSortDirection.Descending : TaskSortDirection.Ascending,
            _ => _deadlineSortDescending ? TaskSortDirection.Descending : TaskSortDirection.Ascending
        };
    }

    private static string GenerateProjectColor(int seed)
    {
        var palette = new[]
        {
            "#3B82F6",
            "#22C55E",
            "#F59E0B",
            "#EF4444",
            "#14B8A6",
            "#A855F7"
        };

        return palette[Math.Abs(seed) % palette.Length];
    }

    private static string BuildSortLabel(string baseLabel, string arrow, bool isSelected)
    {
        return isSelected ? $"{baseLabel} {arrow}" : baseLabel;
    }
}
