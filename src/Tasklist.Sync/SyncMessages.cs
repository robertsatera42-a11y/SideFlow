namespace Tasklist.Sync;

public sealed class SyncInfoResponse
{
    public int ProtocolVersion { get; set; } = SyncProtocol.Version;
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public int Port { get; set; }
    public string CertificateFingerprint { get; set; } = string.Empty;
    public long CurrentRevision { get; set; }
}

public sealed class PairingCompleteRequest
{
    public string PairingToken { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
}

public sealed class PairingCompleteResponse
{
    public int ProtocolVersion { get; set; } = SyncProtocol.Version;
    public string DesktopDeviceId { get; set; } = string.Empty;
    public string DesktopDeviceName { get; set; } = string.Empty;
    public string DeviceSecret { get; set; } = string.Empty;
    public string CertificateFingerprint { get; set; } = string.Empty;
    public long CurrentRevision { get; set; }
}

public sealed class SyncExchangeRequest
{
    public int ProtocolVersion { get; set; } = SyncProtocol.Version;
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string DeviceSecret { get; set; } = string.Empty;
    public long KnownServerRevision { get; set; }
    public List<SyncProjectDto> Projects { get; set; } = new();
    public List<SyncTaskDto> Tasks { get; set; } = new();
}

public sealed class SyncExchangeResponse
{
    public int ProtocolVersion { get; set; } = SyncProtocol.Version;
    public long CurrentRevision { get; set; }
    public List<SyncProjectDto> Projects { get; set; } = new();
    public List<SyncTaskDto> Tasks { get; set; } = new();
}

public sealed class SyncPeerDto
{
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public long LastSyncedRevision { get; set; }
    public bool IsRevoked { get; set; }
}
