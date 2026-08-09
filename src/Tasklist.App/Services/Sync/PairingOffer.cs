namespace Tasklist.App.Services.Sync;

public sealed class PairingOffer
{
    public string Token { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public string CertificateFingerprint { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
}
