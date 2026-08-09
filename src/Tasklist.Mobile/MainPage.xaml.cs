using System.Collections.ObjectModel;
using Tasklist.Mobile.Models;
using Tasklist.Mobile.Services;
using Tasklist.Sync;

namespace Tasklist.Mobile;

public partial class MainPage : ContentPage
{
    private readonly MobileTaskStore _store;
    private readonly MobileSyncClient _syncClient;
    private bool _initialized;

    public MainPage(MobileTaskStore store, MobileSyncClient syncClient)
    {
        InitializeComponent();
        _store = store;
        _syncClient = syncClient;

        PriorityPicker.ItemsSource = Enum.GetValues<SyncTaskPriority>().ToList();
        PriorityPicker.SelectedItem = SyncTaskPriority.Medium;
        TasksCollection.ItemsSource = Tasks;
        ProjectPicker.ItemsSource = Projects;
    }

    public ObservableCollection<MobileTask> Tasks { get; } = new();

    public ObservableCollection<MobileProject> Projects { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        await RefreshAsync();

        var settings = await _store.GetSettingsAsync();
        if (settings.IsPaired)
        {
            await TrySyncAsync("Synced");
        }
    }

    private async void PairButton_Clicked(object? sender, EventArgs e)
    {
        try
        {
            StatusLabel.Text = "Pairing...";
            await _syncClient.PairAsync(PairingPayloadEditor.Text ?? string.Empty);
            await TrySyncAsync("Paired and synced");
        }
        catch (Exception exception)
        {
            StatusLabel.Text = $"Pairing failed: {exception.Message}";
        }
    }

    private async void SyncButton_Clicked(object? sender, EventArgs e)
    {
        await TrySyncAsync("Synced");
    }

    private async void AddProjectButton_Clicked(object? sender, EventArgs e)
    {
        await _store.SaveProjectAsync(ProjectEntry.Text ?? string.Empty);
        ProjectEntry.Text = string.Empty;
        await RefreshAsync();
    }

    private async void AddTaskButton_Clicked(object? sender, EventArgs e)
    {
        if (ProjectPicker.SelectedItem is not MobileProject project)
        {
            StatusLabel.Text = "Choose a project first.";
            return;
        }

        var priority = PriorityPicker.SelectedItem is SyncTaskPriority selectedPriority
            ? selectedPriority
            : SyncTaskPriority.Medium;

        await _store.SaveTaskAsync(new MobileTask
        {
            ProjectId = project.Id,
            Title = TaskTitleEntry.Text ?? string.Empty,
            Notes = TaskNotesEditor.Text ?? string.Empty,
            Priority = priority,
            DueAt = UseDueDateCheckBox.IsChecked
                ? new DateTimeOffset(DueDatePicker.Date)
                : null
        });

        TaskTitleEntry.Text = string.Empty;
        TaskNotesEditor.Text = string.Empty;
        UseDueDateCheckBox.IsChecked = false;
        StatusLabel.Text = "Task saved";
        await RefreshAsync();
    }

    private async void EditTaskButton_Clicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MobileTask task })
        {
            return;
        }

        var title = await DisplayPromptAsync("Edit task", "Title", initialValue: task.Title);
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        var notes = await DisplayPromptAsync("Edit task", "Notes", initialValue: task.Notes) ?? task.Notes;
        task.Title = title;
        task.Notes = notes;
        await _store.SaveTaskAsync(task);
        await RefreshAsync();
    }

    private async void DeleteTaskButton_Clicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MobileTask task })
        {
            return;
        }

        await _store.DeleteTaskAsync(task.Id);
        await RefreshAsync();
    }

    private async Task TrySyncAsync(string successMessage)
    {
        try
        {
            StatusLabel.Text = "Syncing...";
            await _syncClient.SyncAsync();
            await RefreshAsync();
            StatusLabel.Text = $"{successMessage} {DateTime.Now:t}";
        }
        catch (Exception exception)
        {
            StatusLabel.Text = $"Sync failed: {exception.Message}";
        }
    }

    private async Task RefreshAsync()
    {
        await _store.InitializeAsync();

        Projects.Clear();
        foreach (var project in await _store.GetProjectsAsync())
        {
            Projects.Add(project);
        }

        if (ProjectPicker.SelectedItem is null && Projects.Count > 0)
        {
            ProjectPicker.SelectedIndex = 0;
        }

        Tasks.Clear();
        foreach (var task in await _store.GetTasksAsync())
        {
            Tasks.Add(task);
        }
    }
}
