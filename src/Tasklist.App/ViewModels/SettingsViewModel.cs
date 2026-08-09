using System.Collections.ObjectModel;
using Tasklist.App.Infrastructure;
using Tasklist.App.Models;
using Tasklist.App.Services;
using Tasklist.App.Services.Sync;

namespace Tasklist.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly SyncHostService _syncHostService;
    private AppSettings _loadedSettings = new();

    private EdgeSide _edgeSide;
    private double _barWidth = 44;
    private OpenMode _openMode;
    private bool _launchOnStartup;
    private bool _notificationsEnabled = true;
    private bool _syncEnabled;
    private string _syncStatus = "Sync disabled";
    private string _pairingPayload = string.Empty;
    private string _pairingCode = string.Empty;
    private string _pairingExpiresLabel = string.Empty;

    public SettingsViewModel(ISettingsService settingsService, SyncHostService syncHostService)
    {
        _settingsService = settingsService;
        _syncHostService = syncHostService;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        GeneratePairingCodeCommand = new AsyncRelayCommand(GeneratePairingCodeAsync);
        RevokePeerCommand = new AsyncRelayCommand<SyncPeerViewModel>(RevokePeerAsync);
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

    public bool SyncEnabled
    {
        get => _syncEnabled;
        set => SetProperty(ref _syncEnabled, value);
    }

    public string SyncStatus
    {
        get => _syncStatus;
        set => SetProperty(ref _syncStatus, value);
    }

    public string PairingPayload
    {
        get => _pairingPayload;
        set => SetProperty(ref _pairingPayload, value);
    }

    public string PairingCode
    {
        get => _pairingCode;
        set => SetProperty(ref _pairingCode, value);
    }

    public string PairingExpiresLabel
    {
        get => _pairingExpiresLabel;
        set => SetProperty(ref _pairingExpiresLabel, value);
    }

    public ObservableCollection<SyncPeerViewModel> PairedPeers { get; } = new();

    public AsyncRelayCommand SaveCommand { get; }

    public AsyncRelayCommand GeneratePairingCodeCommand { get; }

    public AsyncRelayCommand<SyncPeerViewModel> RevokePeerCommand { get; }

    public event EventHandler? Saved;

    public async Task LoadAsync()
    {
        _loadedSettings = await _settingsService.GetSettingsAsync();
        EdgeSide = EdgeSide.Left;
        BarWidth = _loadedSettings.BarWidth;
        OpenMode = _loadedSettings.OpenMode;
        LaunchOnStartup = _loadedSettings.LaunchOnStartup;
        NotificationsEnabled = _loadedSettings.NotificationsEnabled;
        var syncSettings = await _syncHostService.GetStatusAsync();
        SyncEnabled = !string.Equals(syncSettings, "Sync disabled", StringComparison.Ordinal);
        SyncStatus = syncSettings;
        await LoadPeersAsync();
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

        await _syncHostService.SetSyncEnabledAsync(SyncEnabled);
        SyncStatus = await _syncHostService.GetStatusAsync();
        await LoadPeersAsync();

        Saved?.Invoke(this, EventArgs.Empty);
    }

    private async Task GeneratePairingCodeAsync()
    {
        var offer = await _syncHostService.CreatePairingOfferAsync();
        SyncEnabled = true;
        SyncStatus = await _syncHostService.GetStatusAsync();
        PairingPayload = offer.Payload;
        PairingCode = offer.Token;
        PairingExpiresLabel = $"Expires {offer.ExpiresAt.LocalDateTime:t}";
    }

    private async Task RevokePeerAsync(SyncPeerViewModel? peer)
    {
        if (peer is null)
        {
            return;
        }

        await _syncHostService.RevokePeerAsync(peer.DeviceId);
        await LoadPeersAsync();
    }

    private async Task LoadPeersAsync()
    {
        var peers = await _syncHostService.GetPeersAsync();
        PairedPeers.Clear();
        foreach (var peer in peers)
        {
            PairedPeers.Add(new SyncPeerViewModel(peer));
        }
    }
}
