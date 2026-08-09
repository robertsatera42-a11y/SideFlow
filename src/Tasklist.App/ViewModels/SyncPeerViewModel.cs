using Tasklist.Sync;

namespace Tasklist.App.ViewModels;

public sealed class SyncPeerViewModel
{
    public SyncPeerViewModel(SyncPeerDto peer)
    {
        Model = peer;
    }

    public SyncPeerDto Model { get; }

    public string DeviceId => Model.DeviceId;

    public string DeviceName => Model.DeviceName;

    public string LastSeenLabel => Model.LastSeenAt is null
        ? "Never synced"
        : $"Last sync {Model.LastSeenAt.Value.LocalDateTime:g}";

    public string StatusLabel => Model.IsRevoked ? "Revoked" : "Allowed";
}
