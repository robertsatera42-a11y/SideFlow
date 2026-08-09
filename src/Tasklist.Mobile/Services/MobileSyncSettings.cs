namespace Tasklist.Mobile.Services;

public sealed class MobileSyncSettings
{
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public string DesktopDeviceId { get; set; } = string.Empty;
    public string DeviceSecret { get; set; } = string.Empty;
    public string CertificateFingerprint { get; set; } = string.Empty;
    public long KnownServerRevision { get; set; }

    public bool IsPaired => !string.IsNullOrWhiteSpace(Host)
        && Port > 0
        && !string.IsNullOrWhiteSpace(DeviceSecret)
        && !string.IsNullOrWhiteSpace(CertificateFingerprint);
}
