using System.Windows;
using Microsoft.Win32;
using Tasklist.App.Models;
using Tasklist.App.Services;
using Tasklist.App.Services.Sync;
using Tasklist.App.ViewModels;
using Tasklist.App.Windows;

namespace Tasklist.App;

public sealed class Bootstrapper : IAsyncDisposable
{
    private readonly AppPaths _appPaths = new();
    private readonly AppEventHub _eventHub = new();
    private readonly WindowPlacementService _windowPlacementService = new();
    private readonly StartupService _startupService = new();
    private readonly NotificationService _notificationService = new();

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly DatabaseInitializer _databaseInitializer;
    private readonly SyncStateService _syncStateService;
    private readonly SyncDataService _syncDataService;
    private readonly SyncHostService _syncHostService;
    private readonly TaskRepository _taskRepository;
    private readonly SettingsService _settingsService;
    private readonly PluginCatalogService _pluginCatalogService;
    private readonly TrayIconService _trayIconService;
    private readonly PluginHostService _pluginHostService;

    private EdgeBarWindow? _edgeBarWindow;
    private TaskPanelWindow? _taskPanelWindow;
    private SettingsWindow? _settingsWindow;
    private EdgeBarViewModel? _edgeBarViewModel;
    private TaskPanelViewModel? _taskPanelViewModel;
    private SettingsViewModel? _settingsViewModel;
    private AppSettings _settings = new();

    public Bootstrapper()
    {
        _connectionFactory = new SqliteConnectionFactory(_appPaths);
        _databaseInitializer = new DatabaseInitializer(_connectionFactory);
        _syncStateService = new SyncStateService(_connectionFactory);
        _syncDataService = new SyncDataService(_connectionFactory, _eventHub, _syncStateService);
        _syncHostService = new SyncHostService(_syncStateService, _syncDataService, _notificationService);
        _taskRepository = new TaskRepository(_connectionFactory, _eventHub, _syncStateService);
        _settingsService = new SettingsService(_connectionFactory, _startupService, _eventHub);
        _pluginCatalogService = new PluginCatalogService(_appPaths, _connectionFactory, _eventHub);
        _trayIconService = new TrayIconService(_notificationService);
        _pluginHostService = new PluginHostService(_pluginCatalogService, _taskRepository, _notificationService, _eventHub);
    }

    public async Task StartAsync()
    {
        _appPaths.EnsureCreated();
        await _databaseInitializer.InitializeAsync();
        await _syncStateService.EnsureInitializedAsync();
        _settings = await _settingsService.GetSettingsAsync();

        var settingsAdjusted = false;
        if (_settings.EdgeSide != EdgeSide.Left)
        {
            _settings.EdgeSide = EdgeSide.Left;
            settingsAdjusted = true;
        }

        if (Math.Abs(_settings.BarWidth - 35) > double.Epsilon)
        {
            _settings.BarWidth = 35;
            settingsAdjusted = true;
        }

        if (settingsAdjusted)
        {
            await _settingsService.SaveSettingsAsync(_settings);
        }

        await _startupService.ApplyLaunchOnStartupAsync(_settings.LaunchOnStartup);

        _edgeBarViewModel = new EdgeBarViewModel(_taskRepository, _eventHub);
        _taskPanelViewModel = new TaskPanelViewModel(_taskRepository, _pluginCatalogService, _eventHub, _notificationService);
        _settingsViewModel = new SettingsViewModel(_settingsService, _syncHostService);

        _edgeBarWindow = new EdgeBarWindow(_windowPlacementService) { DataContext = _edgeBarViewModel };
        _taskPanelWindow = new TaskPanelWindow(_windowPlacementService) { DataContext = _taskPanelViewModel };

        _edgeBarWindow.ToggleRequested += async (_, _) => await TogglePanelAsync();
        _edgeBarWindow.HoverRequested += async (_, _) => await OpenPanelAsync();
        _edgeBarWindow.MenuTopChanged += async (_, eventArgs) => await PersistMenuTopAsync(eventArgs.Top);
        _taskPanelWindow.CloseRequested += async (_, _) => await ClosePanelAsync();
        _taskPanelWindow.InstallPluginRequested += async (_, _) => await InstallPluginAsync();
        _taskPanelWindow.MenuTopChanged += async (_, eventArgs) => await PersistMenuTopAsync(eventArgs.Top);

        _trayIconService.Initialize();
        _trayIconService.OpenRequested += async (_, _) => await TogglePanelAsync();
        _trayIconService.SettingsRequested += async (_, _) => await ShowSettingsAsync();
        _trayIconService.ExitRequested += (_, _) => WpfApplication.Current.Shutdown();

        _notificationService.NotificationClicked += async (_, _) => await OpenPanelAsync();
        _eventHub.SettingsChanged += async (_, _) => await ReloadSettingsAsync();

        ApplyWindowSettings();
        _edgeBarWindow.Show();

        await _edgeBarViewModel.RefreshAsync();
        await _taskPanelViewModel.InitializeAsync();
        await ShowLaunchExperienceAsync();
        await _pluginHostService.StartAsync();
        await _syncHostService.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _trayIconService.Dispose();
        await _syncHostService.DisposeAsync();
        await _pluginHostService.DisposeAsync();
        _notificationService.Dispose();
    }

    private void ApplyWindowSettings()
    {
        if (_edgeBarWindow is null || _taskPanelWindow is null)
        {
            return;
        }

        _edgeBarWindow.ApplySettings(_settings);
        _taskPanelWindow.ApplySettings(_settings);

        var edgeBounds = _windowPlacementService.GetEdgeBarBounds(_settings);
        _edgeBarWindow.Left = edgeBounds.Left;
        _edgeBarWindow.Top = edgeBounds.Top;
        _edgeBarWindow.Width = edgeBounds.Width;
        _edgeBarWindow.Height = edgeBounds.Height;
    }

    private async Task TogglePanelAsync()
    {
        if (_taskPanelWindow?.IsOpen == true)
        {
            await ClosePanelAsync();
        }
        else
        {
            await OpenPanelAsync();
        }
    }

    private async Task OpenPanelAsync()
    {
        if (_taskPanelWindow is null || _taskPanelViewModel is null || _edgeBarViewModel is null || _edgeBarWindow is null)
        {
            return;
        }

        await _taskPanelViewModel.LoadAsync();
        _edgeBarWindow.Hide();
        await _taskPanelWindow.ShowAnimatedAsync();
        _edgeBarViewModel.IsPanelOpen = true;
    }

    private async Task ClosePanelAsync()
    {
        if (_taskPanelWindow is null || _edgeBarViewModel is null || _edgeBarWindow is null)
        {
            return;
        }

        await _taskPanelWindow.HideAnimatedAsync();
        _edgeBarWindow.Show();
        _edgeBarViewModel.IsPanelOpen = false;
    }

    private async Task ShowSettingsAsync()
    {
        if (_settingsViewModel is null || _taskPanelWindow is null)
        {
            return;
        }

        await _settingsViewModel.LoadAsync();

        _settingsWindow?.Close();
        _settingsWindow = new SettingsWindow(_settingsViewModel)
        {
            Owner = _taskPanelWindow.IsOpen ? _taskPanelWindow : _edgeBarWindow
        };

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private async Task ReloadSettingsAsync()
    {
        _settings = await _settingsService.GetSettingsAsync();
        _settings.EdgeSide = EdgeSide.Left;
        ApplyWindowSettings();
        if (_edgeBarViewModel is not null)
        {
            await _edgeBarViewModel.RefreshAsync();
        }
    }

    private async Task InstallPluginAsync()
    {
        if (_taskPanelViewModel is null)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Install {AppIdentity.Name} Plugin",
            Filter = "Plugin packages (*.zip;*.taskplugin)|*.zip;*.taskplugin|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog(_taskPanelWindow) != true)
        {
            return;
        }

        try
        {
            var installed = await _pluginCatalogService.InstallPluginAsync(dialog.FileName);
            await _pluginHostService.StartInstalledPluginAsync(installed);
            _notificationService.ShowNotification(AppIdentity.Name, $"Installed plugin '{installed.Name}'.");
            await _taskPanelViewModel.InitializeAsync();
        }
        catch (Exception exception)
        {
            _notificationService.ShowNotification(AppIdentity.Name, $"Plugin install failed: {exception.Message}");
        }
    }

    private async Task ShowLaunchExperienceAsync()
    {
        if (_taskPanelWindow is null || _edgeBarViewModel is null || _edgeBarWindow is null)
        {
            return;
        }

        await _taskPanelWindow.ShowOpenAsync();
        _edgeBarWindow.Hide();
        _edgeBarViewModel.IsPanelOpen = true;
    }

    private async Task PersistMenuTopAsync(double top)
    {
        if (_taskPanelWindow is null || _edgeBarWindow is null)
        {
            return;
        }

        _settings.EdgeSide = EdgeSide.Left;
        _settings.MenuTop = top;
        await _taskPanelWindow.ApplyDockPositionAsync(_settings);
        _edgeBarWindow.ApplySettings(_settings);

        var edgeBounds = _windowPlacementService.GetEdgeBarBounds(_settings);
        _edgeBarWindow.Left = edgeBounds.Left;
        _edgeBarWindow.Top = edgeBounds.Top;
        _edgeBarWindow.Width = edgeBounds.Width;
        _edgeBarWindow.Height = edgeBounds.Height;

        await _settingsService.SaveSettingsAsync(_settings);
    }
}
