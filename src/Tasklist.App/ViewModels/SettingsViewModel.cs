using Tasklist.App.Infrastructure;
using Tasklist.App.Models;
using Tasklist.App.Services;

namespace Tasklist.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private AppSettings _loadedSettings = new();

    private EdgeSide _edgeSide;
    private double _barWidth = 44;
    private OpenMode _openMode;
    private bool _launchOnStartup;
    private bool _notificationsEnabled = true;

    public SettingsViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
    }

    public IReadOnlyList<EdgeSide> EdgeSideOptions { get; } = new[] { EdgeSide.Left };

    public Array OpenModeOptions => Enum.GetValues(typeof(OpenMode));

    public EdgeSide EdgeSide
    {
        get => _edgeSide;
        set => SetProperty(ref _edgeSide, value);
    }

    public double BarWidth
    {
        get => _barWidth;
        set => SetProperty(ref _barWidth, Math.Clamp(value, 28, 72));
    }

    public OpenMode OpenMode
    {
        get => _openMode;
        set => SetProperty(ref _openMode, value);
    }

    public bool LaunchOnStartup
    {
        get => _launchOnStartup;
        set => SetProperty(ref _launchOnStartup, value);
    }

    public bool NotificationsEnabled
    {
        get => _notificationsEnabled;
        set => SetProperty(ref _notificationsEnabled, value);
    }

    public AsyncRelayCommand SaveCommand { get; }

    public event EventHandler? Saved;

    public async Task LoadAsync()
    {
        _loadedSettings = await _settingsService.GetSettingsAsync();
        EdgeSide = EdgeSide.Left;
        BarWidth = _loadedSettings.BarWidth;
        OpenMode = _loadedSettings.OpenMode;
        LaunchOnStartup = _loadedSettings.LaunchOnStartup;
        NotificationsEnabled = _loadedSettings.NotificationsEnabled;
    }

    private async Task SaveAsync()
    {
        await _settingsService.SaveSettingsAsync(new AppSettings
        {
            EdgeSide = EdgeSide.Left,
            BarWidth = BarWidth,
            MenuTop = _loadedSettings.MenuTop,
            OpenMode = OpenMode,
            LaunchOnStartup = LaunchOnStartup,
            NotificationsEnabled = NotificationsEnabled,
            HasCompletedFirstLaunch = _loadedSettings.HasCompletedFirstLaunch
        });

        Saved?.Invoke(this, EventArgs.Empty);
    }
}
