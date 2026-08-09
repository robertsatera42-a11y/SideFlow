using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Data.Sqlite;
using Tasklist.Sync;

namespace Tasklist.App.Services.Sync;

public sealed class SyncStateService
{
    private const int DefaultPort = 58764;

    private readonly ISqliteConnectionFactory _connectionFactory;

    public SyncStateService(ISqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task EnsureInitializedAsync()
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var existing = connection.CreateCommand();
        existing.CommandText = "SELECT COUNT(*) FROM SyncSettings WHERE Id = 1;";

        if (Convert.ToInt32(await existing.ExecuteScalarAsync()) == 0)
        {
            var deviceName = Environment.MachineName;
            var password = CreateSecret();
            var certificate = CreateCertificate(deviceName, password);
            var deviceId = Guid.NewGuid().ToString("N");

            var insert = connection.CreateCommand();
            insert.CommandText =
                """
                INSERT INTO SyncSettings (Id, DeviceId, DeviceName, SyncEnabled, Port, CertificatePfxBase64, CertificatePassword, CurrentRevision)
                VALUES (1, $deviceId, $deviceName, 0, $port, $certificate, $password, 0);
                """;
            insert.Parameters.AddWithValue("$deviceId", deviceId);
            insert.Parameters.AddWithValue("$deviceName", deviceName);
            insert.Parameters.AddWithValue("$port", DefaultPort);
            insert.Parameters.AddWithValue("$certificate", certificate);
            insert.Parameters.AddWithValue("$password", password);
            await insert.ExecuteNonQueryAsync();
        }

        await StampExistingRowsAsync(connection);
    }

    public async Task<SyncSettingsRecord> GetSettingsAsync()
    {
        await EnsureInitializedAsync();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT DeviceId, DeviceName, SyncEnabled, Port, CertificatePfxBase64, CertificatePassword, CurrentRevision
            FROM SyncSettings
            WHERE Id = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException("Sync settings were not initialized.");
        }

        return new SyncSettingsRecord
        {
            DeviceId = reader.GetString(0),
            DeviceName = reader.GetString(1),
            SyncEnabled = reader.GetBoolean(2),
            Port = reader.GetInt32(3),
            CertificatePfxBase64 = reader.GetString(4),
            CertificatePassword = reader.GetString(5),
            CurrentRevision = reader.GetInt64(6)
        };
    }

    public async Task SetSyncEnabledAsync(bool enabled)
    {
        await EnsureInitializedAsync();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "UPDATE SyncSettings SET SyncEnabled = $enabled WHERE Id = 1;";
        command.Parameters.AddWithValue("$enabled", enabled);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<string> GetLocalDeviceIdAsync()
    {
        return (await GetSettingsAsync()).DeviceId;
    }

    public async Task<long> GetCurrentRevisionAsync()
    {
        return (await GetSettingsAsync()).CurrentRevision;
    }

    public async Task<long> GetNextRevisionAsync()
    {
        await EnsureInitializedAsync();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var read = connection.CreateCommand();
        read.Transaction = (SqliteTransaction)transaction;
        read.CommandText = "SELECT CurrentRevision FROM SyncSettings WHERE Id = 1;";
        var nextRevision = Convert.ToInt64(await read.ExecuteScalarAsync()) + 1;

        var update = connection.CreateCommand();
        update.Transaction = (SqliteTransaction)transaction;
        update.CommandText = "UPDATE SyncSettings SET CurrentRevision = $revision WHERE Id = 1;";
        update.Parameters.AddWithValue("$revision", nextRevision);
        await update.ExecuteNonQueryAsync();

        await transaction.CommitAsync();
        return nextRevision;
    }

    public async Task<X509Certificate2> GetCertificateAsync()
    {
        var settings = await GetSettingsAsync();
        return new X509Certificate2(
            Convert.FromBase64String(settings.CertificatePfxBase64),
            settings.CertificatePassword,
            X509KeyStorageFlags.EphemeralKeySet);
    }

    public async Task<string> GetCertificateFingerprintAsync()
    {
        using var certificate = await GetCertificateAsync();
        return certificate.GetCertHashString(HashAlgorithmName.SHA256).ToUpperInvariant();
    }

    public async Task<IReadOnlyList<SyncPeerDto>> GetPeersAsync()
    {
        await EnsureInitializedAsync();

        var peers = new List<SyncPeerDto>();
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT DeviceId, DeviceName, CreatedAt, LastSeenAt, LastSyncedRevision, IsRevoked
            FROM PairedPeers
            ORDER BY CreatedAt DESC;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            peers.Add(new SyncPeerDto
            {
                DeviceId = reader.GetString(0),
                DeviceName = reader.GetString(1),
                CreatedAt = DateTimeOffset.Parse(reader.GetString(2)),
                LastSeenAt = reader.IsDBNull(3) ? null : DateTimeOffset.Parse(reader.GetString(3)),
                LastSyncedRevision = reader.GetInt64(4),
                IsRevoked = reader.GetBoolean(5)
            });
        }

        return peers;
    }

    public async Task<string> PairDeviceAsync(string deviceId, string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new InvalidOperationException("Device id is required.");
        }

        var secret = CreateSecret();
        var now = DateTimeOffset.UtcNow.ToString("O");

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO PairedPeers (DeviceId, DeviceName, DeviceSecret, CreatedAt, LastSeenAt, LastSyncedRevision, IsRevoked)
            VALUES ($deviceId, $deviceName, $secret, $createdAt, NULL, 0, 0)
            ON CONFLICT(DeviceId) DO UPDATE SET
                DeviceName = excluded.DeviceName,
                DeviceSecret = excluded.DeviceSecret,
                IsRevoked = 0;
            """;
        command.Parameters.AddWithValue("$deviceId", deviceId);
        command.Parameters.AddWithValue("$deviceName", string.IsNullOrWhiteSpace(deviceName) ? "Mobile device" : deviceName.Trim());
        command.Parameters.AddWithValue("$secret", secret);
        command.Parameters.AddWithValue("$createdAt", now);
        await command.ExecuteNonQueryAsync();

        return secret;
    }

    public async Task<bool> ValidatePeerAsync(string deviceId, string deviceSecret)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(deviceSecret))
        {
            return false;
        }

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT DeviceSecret
            FROM PairedPeers
            WHERE DeviceId = $deviceId AND IsRevoked = 0;
            """;
        command.Parameters.AddWithValue("$deviceId", deviceId);

        var storedSecret = await command.ExecuteScalarAsync() as string;
        if (storedSecret is null)
        {
            return false;
        }

        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(storedSecret),
                Convert.FromBase64String(deviceSecret));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public async Task TouchPeerAsync(string deviceId, long revision)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE PairedPeers
            SET LastSeenAt = $lastSeenAt,
                LastSyncedRevision = $revision
            WHERE DeviceId = $deviceId;
            """;
        command.Parameters.AddWithValue("$lastSeenAt", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$revision", revision);
        command.Parameters.AddWithValue("$deviceId", deviceId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task RevokePeerAsync(string deviceId)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "UPDATE PairedPeers SET IsRevoked = 1 WHERE DeviceId = $deviceId;";
        command.Parameters.AddWithValue("$deviceId", deviceId);
        await command.ExecuteNonQueryAsync();
    }

    private static string CreateSecret()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    }

    private static string CreateCertificate(string deviceName, string password)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={deviceName} SideFlow Sync",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
            critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(System.Net.IPAddress.Loopback);
        san.AddIpAddress(System.Net.IPAddress.IPv6Loopback);
        request.CertificateExtensions.Add(san.Build());

        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(10));

        return Convert.ToBase64String(certificate.Export(X509ContentType.Pfx, password));
    }

    private static async Task StampExistingRowsAsync(SqliteConnection connection)
    {
        var settingsCommand = connection.CreateCommand();
        settingsCommand.CommandText = "SELECT DeviceId, CurrentRevision FROM SyncSettings WHERE Id = 1;";

        string deviceId;
        long currentRevision;
        await using (var reader = await settingsCommand.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync())
            {
                return;
            }

            deviceId = reader.GetString(0);
            currentRevision = reader.GetInt64(1);
        }

        var unstampedCommand = connection.CreateCommand();
        unstampedCommand.CommandText =
            """
            SELECT
                (SELECT COUNT(*) FROM Projects WHERE SyncRevision = 0) +
                (SELECT COUNT(*) FROM Tasks WHERE SyncRevision = 0);
            """;

        if (Convert.ToInt32(await unstampedCommand.ExecuteScalarAsync()) == 0)
        {
            return;
        }

        var revision = Math.Max(currentRevision, 1);

        var stampProjects = connection.CreateCommand();
        stampProjects.CommandText =
            """
            UPDATE Projects
            SET SyncRevision = $revision,
                UpdatedByDeviceId = $deviceId,
                UpdatedAt = COALESCE(NULLIF(UpdatedAt, ''), CreatedAt)
            WHERE SyncRevision = 0;
            """;
        stampProjects.Parameters.AddWithValue("$revision", revision);
        stampProjects.Parameters.AddWithValue("$deviceId", deviceId);
        await stampProjects.ExecuteNonQueryAsync();

        var stampTasks = connection.CreateCommand();
        stampTasks.CommandText =
            """
            UPDATE Tasks
            SET SyncRevision = $revision,
                UpdatedByDeviceId = $deviceId
            WHERE SyncRevision = 0;
            """;
        stampTasks.Parameters.AddWithValue("$revision", revision);
        stampTasks.Parameters.AddWithValue("$deviceId", deviceId);
        await stampTasks.ExecuteNonQueryAsync();

        var updateRevision = connection.CreateCommand();
        updateRevision.CommandText = "UPDATE SyncSettings SET CurrentRevision = $revision WHERE Id = 1 AND CurrentRevision < $revision;";
        updateRevision.Parameters.AddWithValue("$revision", revision);
        await updateRevision.ExecuteNonQueryAsync();
    }
}
