using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Tasklist.App.Models;

namespace Tasklist.App.Services;

public sealed class PluginCatalogService : IPluginCatalog
{
    private static readonly HashSet<string> AllowedPermissions =
    [
        "tasks.read",
        "tasks.write",
        "notifications.send",
        "actions.register"
    ];

    private readonly AppPaths _appPaths;
    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly IAppEventHub _eventHub;

    public PluginCatalogService(
        AppPaths appPaths,
        ISqliteConnectionFactory connectionFactory,
        IAppEventHub eventHub)
    {
        _appPaths = appPaths;
        _connectionFactory = connectionFactory;
        _eventHub = eventHub;
    }

    public async Task<IReadOnlyList<InstalledPlugin>> GetInstalledPluginsAsync()
    {
        var items = new List<InstalledPlugin>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, PluginId, Name, Version, TargetApp, InstallPath, PermissionsJson, InstalledAt, IsEnabled
            FROM InstalledPlugins
            ORDER BY InstalledAt DESC;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new InstalledPlugin
            {
                Id = Guid.Parse(reader.GetString(0)),
                PluginId = reader.GetString(1),
                Name = reader.GetString(2),
                Version = reader.GetString(3),
                TargetApp = reader.GetString(4),
                InstallPath = reader.GetString(5),
                PermissionsJson = reader.GetString(6),
                InstalledAt = DateTimeOffset.Parse(reader.GetString(7)),
                IsEnabled = reader.GetBoolean(8)
            });
        }

        return items;
    }

    public async Task<InstalledPlugin> InstallPluginAsync(string packagePath)
    {
        if (!File.Exists(packagePath) && !Directory.Exists(packagePath))
        {
            throw new FileNotFoundException("Plugin package not found.", packagePath);
        }

        var stagingDirectory = Path.Combine(_appPaths.PackagesDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDirectory);

        if (Directory.Exists(packagePath))
        {
            CopyDirectory(packagePath, stagingDirectory);
        }
        else
        {
            ZipFile.ExtractToDirectory(packagePath, stagingDirectory);
        }

        var manifestPath = Path.Combine(stagingDirectory, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            throw new InvalidOperationException("Plugin package must contain manifest.json.");
        }

        var manifest = JsonSerializer.Deserialize<PluginManifest>(await File.ReadAllTextAsync(manifestPath))
            ?? throw new InvalidOperationException("Plugin manifest is invalid.");

        ValidateManifest(manifest);

        var installDirectory = Path.Combine(_appPaths.PluginsDirectory, manifest.Id);
        if (Directory.Exists(installDirectory))
        {
            Directory.Delete(installDirectory, recursive: true);
        }

        Directory.Move(stagingDirectory, installDirectory);

        var installed = new InstalledPlugin
        {
            Id = Guid.NewGuid(),
            PluginId = manifest.Id,
            Name = manifest.Name,
            Version = manifest.Version,
            TargetApp = manifest.TargetApp,
            InstallPath = installDirectory,
            PermissionsJson = JsonSerializer.Serialize(manifest.Permissions),
            InstalledAt = DateTimeOffset.UtcNow,
            IsEnabled = true
        };

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO InstalledPlugins (Id, PluginId, Name, Version, TargetApp, InstallPath, PermissionsJson, InstalledAt, IsEnabled)
            VALUES ($id, $pluginId, $name, $version, $targetApp, $installPath, $permissionsJson, $installedAt, $isEnabled)
            ON CONFLICT(PluginId) DO UPDATE SET
                Id = excluded.Id,
                Name = excluded.Name,
                Version = excluded.Version,
                TargetApp = excluded.TargetApp,
                InstallPath = excluded.InstallPath,
                PermissionsJson = excluded.PermissionsJson,
                InstalledAt = excluded.InstalledAt,
                IsEnabled = excluded.IsEnabled;
            """;

        command.Parameters.AddWithValue("$id", installed.Id.ToString());
        command.Parameters.AddWithValue("$pluginId", installed.PluginId);
        command.Parameters.AddWithValue("$name", installed.Name);
        command.Parameters.AddWithValue("$version", installed.Version);
        command.Parameters.AddWithValue("$targetApp", installed.TargetApp);
        command.Parameters.AddWithValue("$installPath", installed.InstallPath);
        command.Parameters.AddWithValue("$permissionsJson", installed.PermissionsJson);
        command.Parameters.AddWithValue("$installedAt", installed.InstalledAt.ToString("O"));
        command.Parameters.AddWithValue("$isEnabled", installed.IsEnabled);

        await command.ExecuteNonQueryAsync();
        _eventHub.PublishPluginsChanged();
        return installed;
    }

    private static void ValidateManifest(PluginManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.Id)
            || string.IsNullOrWhiteSpace(manifest.Name)
            || string.IsNullOrWhiteSpace(manifest.TargetApp)
            || string.IsNullOrWhiteSpace(manifest.Entrypoint))
        {
            throw new InvalidOperationException("Plugin manifest is missing required fields.");
        }

        if (manifest.Permissions.Any(permission => !AllowedPermissions.Contains(permission)))
        {
            throw new InvalidOperationException("Plugin requests unsupported permissions.");
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var file in Directory.GetFiles(sourceDirectory))
        {
            File.Copy(file, Path.Combine(destinationDirectory, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(sourceDirectory))
        {
            var childDestination = Path.Combine(destinationDirectory, Path.GetFileName(directory));
            CopyDirectory(directory, childDestination);
        }
    }
}
