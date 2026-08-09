using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Tasklist.Sync;

namespace Tasklist.Mobile.Services;

public sealed class MobileSyncClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly MobileTaskStore _store;

    public MobileSyncClient(MobileTaskStore store)
    {
        _store = store;
    }

    public async Task PairAsync(string payload)
    {
        if (!TryParsePairingPayload(payload, out var host, out var port, out var token, out var fingerprint))
        {
            throw new InvalidOperationException("Pairing payload is not valid.");
        }

        var settings = await _store.GetSettingsAsync();
        settings.Host = host;
        settings.Port = port;
        settings.CertificateFingerprint = fingerprint;

        using var client = CreateClient(settings);
        var response = await client.PostAsJsonAsync("/pair/complete", new PairingCompleteRequest
        {
            PairingToken = token,
            DeviceId = settings.DeviceId,
            DeviceName = settings.DeviceName
        }, JsonOptions);

        response.EnsureSuccessStatusCode();
        var paired = await response.Content.ReadFromJsonAsync<PairingCompleteResponse>(JsonOptions)
            ?? throw new InvalidOperationException("Pairing response was empty.");

        settings.DesktopDeviceId = paired.DesktopDeviceId;
        settings.DeviceSecret = paired.DeviceSecret;
        settings.CertificateFingerprint = paired.CertificateFingerprint;
        settings.KnownServerRevision = paired.CurrentRevision;
        await _store.SaveSettingsAsync(settings);
    }

    public async Task SyncAsync()
    {
        var settings = await _store.GetSettingsAsync();
        if (!settings.IsPaired)
        {
            throw new InvalidOperationException("Pair the phone with SideFlow first.");
        }

        var request = new SyncExchangeRequest
        {
            DeviceId = settings.DeviceId,
            DeviceName = settings.DeviceName,
            DeviceSecret = settings.DeviceSecret,
            KnownServerRevision = settings.KnownServerRevision,
            Projects = (await _store.GetDirtyProjectsAsync()).ToList(),
            Tasks = (await _store.GetDirtyTasksAsync()).ToList()
        };

        using var client = CreateClient(settings);
        var response = await client.PostAsJsonAsync("/sync/exchange", request, JsonOptions);
        response.EnsureSuccessStatusCode();

        var exchange = await response.Content.ReadFromJsonAsync<SyncExchangeResponse>(JsonOptions)
            ?? throw new InvalidOperationException("Sync response was empty.");

        await _store.ApplyRemoteChangesAsync(exchange);
    }

    private static HttpClient CreateClient(MobileSyncSettings settings)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            {
                if (certificate is null)
                {
                    return false;
                }

                var actual = NormalizeFingerprint(certificate.GetCertHashString(HashAlgorithmName.SHA256));
                var expected = NormalizeFingerprint(settings.CertificateFingerprint);
                return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
            }
        };

        return new HttpClient(handler)
        {
            BaseAddress = new Uri($"https://{settings.Host}:{settings.Port}")
        };
    }

    private static bool TryParsePairingPayload(
        string payload,
        out string host,
        out int port,
        out string token,
        out string fingerprint)
    {
        host = string.Empty;
        port = 0;
        token = string.Empty;
        fingerprint = string.Empty;

        if (!Uri.TryCreate(payload.Trim(), UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, SyncProtocol.AppScheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(uri.Host, "pair", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var query = uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => Uri.UnescapeDataString(parts[0]), parts => Uri.UnescapeDataString(parts[1]));

        return query.TryGetValue("host", out host)
            && query.TryGetValue("port", out var portValue)
            && int.TryParse(portValue, out port)
            && query.TryGetValue("token", out token)
            && query.TryGetValue("fingerprint", out fingerprint);
    }

    private static string NormalizeFingerprint(string fingerprint)
    {
        return fingerprint.Replace(":", string.Empty, StringComparison.Ordinal).Trim().ToUpperInvariant();
    }
}
