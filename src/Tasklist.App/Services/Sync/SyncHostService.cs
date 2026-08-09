using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Tasklist.Sync;

namespace Tasklist.App.Services.Sync;

public sealed class SyncHostService : IAsyncDisposable
{
    private static readonly TimeSpan PairingTokenLifetime = TimeSpan.FromMinutes(10);

    private readonly SyncStateService _syncState;
    private readonly SyncDataService _syncData;
    private readonly INotificationService _notificationService;
    private readonly SemaphoreSlim _lifetimeLock = new(1, 1);

    private IHost? _host;
    private string? _pairingToken;
    private DateTimeOffset _pairingTokenExpiresAt;

    public SyncHostService(
        SyncStateService syncState,
        SyncDataService syncData,
        INotificationService notificationService)
    {
        _syncState = syncState;
        _syncData = syncData;
        _notificationService = notificationService;
    }

    public async Task StartAsync()
    {
        var settings = await _syncState.GetSettingsAsync();
        if (settings.SyncEnabled)
        {
            await EnsureStartedAsync(settings);
        }
    }

    public async Task SetSyncEnabledAsync(bool enabled)
    {
        await _syncState.SetSyncEnabledAsync(enabled);
        if (enabled)
        {
            await EnsureStartedAsync(await _syncState.GetSettingsAsync());
        }
        else
        {
            await StopAsync();
        }
    }

    public async Task<PairingOffer> CreatePairingOfferAsync()
    {
        await SetSyncEnabledAsync(true);
        var settings = await _syncState.GetSettingsAsync();
        var host = NetworkAddressService.GetBestLanAddress();
        var fingerprint = await _syncState.GetCertificateFingerprintAsync();

        _pairingToken = CreatePairingToken();
        _pairingTokenExpiresAt = DateTimeOffset.UtcNow.Add(PairingTokenLifetime);

        var payload = string.Join('&',
            $"{SyncProtocol.AppScheme}://pair?host={Uri.EscapeDataString(host)}",
            $"port={settings.Port}",
            $"token={Uri.EscapeDataString(_pairingToken)}",
            $"fingerprint={Uri.EscapeDataString(fingerprint)}",
            $"desktopDeviceId={Uri.EscapeDataString(settings.DeviceId)}");

        return new PairingOffer
        {
            Token = _pairingToken,
            ExpiresAt = _pairingTokenExpiresAt,
            Host = host,
            Port = settings.Port,
            CertificateFingerprint = fingerprint,
            Payload = payload
        };
    }

    public async Task<string> GetStatusAsync()
    {
        var settings = await _syncState.GetSettingsAsync();
        if (!settings.SyncEnabled)
        {
            return "Sync disabled";
        }

        var host = NetworkAddressService.GetBestLanAddress();
        return _host is null
            ? "Sync enabled, endpoint not running"
            : $"Sync listening at https://{host}:{settings.Port}";
    }

    public Task<IReadOnlyList<SyncPeerDto>> GetPeersAsync()
    {
        return _syncState.GetPeersAsync();
    }

    public Task RevokePeerAsync(string deviceId)
    {
        return _syncState.RevokePeerAsync(deviceId);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _lifetimeLock.Dispose();
    }

    private async Task EnsureStartedAsync(SyncSettingsRecord settings)
    {
        await _lifetimeLock.WaitAsync();
        try
        {
            if (_host is not null)
            {
                return;
            }

            var certificate = await _syncState.GetCertificateAsync();
            _host = Host.CreateDefaultBuilder()
                .ConfigureWebHostDefaults(builder =>
                {
                    builder.ConfigureKestrel(options =>
                    {
                        options.Listen(IPAddress.Any, settings.Port, listenOptions => listenOptions.UseHttps(certificate));
                    });

                    builder.Configure(app =>
                    {
                        app.UseRouting();
                        app.UseEndpoints(endpoints =>
                        {
                            endpoints.MapGet("/sync/info", GetInfoAsync);
                            endpoints.MapPost("/pair/complete", CompletePairingAsync);
                            endpoints.MapPost("/sync/exchange", ExchangeAsync);
                        });
                    });
                })
                .Build();

            try
            {
                await _host.StartAsync();
            }
            catch (Exception exception)
            {
                await _host.StopAsync();
                _host.Dispose();
                _host = null;
                _notificationService.ShowNotification(AppIdentity.Name, $"Sync failed to start: {exception.Message}");
            }
        }
        finally
        {
            _lifetimeLock.Release();
        }
    }

    private async Task StopAsync()
    {
        await _lifetimeLock.WaitAsync();
        try
        {
            if (_host is null)
            {
                return;
            }

            await _host.StopAsync();
            _host.Dispose();
            _host = null;
        }
        finally
        {
            _lifetimeLock.Release();
        }
    }

    private async Task<IResult> GetInfoAsync()
    {
        var settings = await _syncState.GetSettingsAsync();
        return Results.Json(new SyncInfoResponse
        {
            DeviceId = settings.DeviceId,
            DeviceName = settings.DeviceName,
            Port = settings.Port,
            CertificateFingerprint = await _syncState.GetCertificateFingerprintAsync(),
            CurrentRevision = settings.CurrentRevision
        });
    }

    private async Task<IResult> CompletePairingAsync(PairingCompleteRequest request)
    {
        if (!IsPairingTokenValid(request.PairingToken))
        {
            return Results.Unauthorized();
        }

        var settings = await _syncState.GetSettingsAsync();
        var secret = await _syncState.PairDeviceAsync(request.DeviceId, request.DeviceName);

        return Results.Json(new PairingCompleteResponse
        {
            DesktopDeviceId = settings.DeviceId,
            DesktopDeviceName = settings.DeviceName,
            DeviceSecret = secret,
            CertificateFingerprint = await _syncState.GetCertificateFingerprintAsync(),
            CurrentRevision = await _syncState.GetCurrentRevisionAsync()
        });
    }

    private async Task<IResult> ExchangeAsync(SyncExchangeRequest request)
    {
        if (!await _syncState.ValidatePeerAsync(request.DeviceId, request.DeviceSecret))
        {
            return Results.Unauthorized();
        }

        if (request.ProtocolVersion != SyncProtocol.Version)
        {
            return Results.BadRequest(new { error = "Unsupported sync protocol version." });
        }

        return Results.Json(await _syncData.ExchangeAsync(request));
    }

    private bool IsPairingTokenValid(string token)
    {
        return !string.IsNullOrWhiteSpace(_pairingToken)
            && DateTimeOffset.UtcNow <= _pairingTokenExpiresAt
            && CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(_pairingToken),
                System.Text.Encoding.UTF8.GetBytes(token));
    }

    private static string CreatePairingToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
