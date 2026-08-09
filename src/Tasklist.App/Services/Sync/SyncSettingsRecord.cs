namespace Tasklist.App.Services.Sync;

public sealed class SyncSettingsRecord
{
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public bool SyncEnabled { get; set; }
    public int Port { get; set; } = 58764;
    public string CertificatePfxBase64 { get; set; } = string.Empty;
    public string CertificatePassword { get; set; } = string.Empty;
    public long CurrentRevision { get; set; }
}
