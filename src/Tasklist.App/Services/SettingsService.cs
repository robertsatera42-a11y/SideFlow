using Microsoft.Data.Sqlite;
using Tasklist.App.Models;

namespace Tasklist.App.Services;

public sealed class SettingsService : ISettingsService
{
    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly IStartupService _startupService;
    private readonly IAppEventHub _eventHub;

    public SettingsService(
        ISqliteConnectionFactory connectionFactory,
        IStartupService startupService,
        IAppEventHub eventHub)
    {
        _connectionFactory = connectionFactory;
        _startupService = startupService;
        _eventHub = eventHub;
    }

    public async Task<AppSettings> GetSettingsAsync()
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT EdgeSide, BarWidth, MenuTop, OpenMode, LaunchOnStartup, NotificationsEnabled, HasCompletedFirstLaunch
            FROM Settings
            WHERE Id = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new AppSettings();
        }

        return new AppSettings
        {
            EdgeSide = EdgeSide.Left,
            BarWidth = reader.GetDouble(1),
            MenuTop = reader.IsDBNull(2) ? null : reader.GetDouble(2),
            OpenMode = (OpenMode)reader.GetInt32(3),
            LaunchOnStartup = reader.GetBoolean(4),
            NotificationsEnabled = reader.GetBoolean(5),
            HasCompletedFirstLaunch = reader.GetBoolean(6)
        };
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO Settings (Id, EdgeSide, BarWidth, MenuTop, OpenMode, LaunchOnStartup, NotificationsEnabled, HasCompletedFirstLaunch)
            VALUES (1, $edgeSide, $barWidth, $menuTop, $openMode, $launchOnStartup, $notificationsEnabled, $hasCompletedFirstLaunch)
            ON CONFLICT(Id) DO UPDATE SET
                EdgeSide = excluded.EdgeSide,
                BarWidth = excluded.BarWidth,
                MenuTop = excluded.MenuTop,
                OpenMode = excluded.OpenMode,
                LaunchOnStartup = excluded.LaunchOnStartup,
                NotificationsEnabled = excluded.NotificationsEnabled,
                HasCompletedFirstLaunch = excluded.HasCompletedFirstLaunch;
            """;

        command.Parameters.AddWithValue("$edgeSide", (int)EdgeSide.Left);
        command.Parameters.AddWithValue("$barWidth", settings.BarWidth);
        command.Parameters.AddWithValue("$menuTop", settings.MenuTop.HasValue ? settings.MenuTop.Value : DBNull.Value);
        command.Parameters.AddWithValue("$openMode", (int)settings.OpenMode);
        command.Parameters.AddWithValue("$launchOnStartup", settings.LaunchOnStartup);
        command.Parameters.AddWithValue("$notificationsEnabled", settings.NotificationsEnabled);
        command.Parameters.AddWithValue("$hasCompletedFirstLaunch", settings.HasCompletedFirstLaunch);

        await command.ExecuteNonQueryAsync();
        await _startupService.ApplyLaunchOnStartupAsync(settings.LaunchOnStartup);
        _eventHub.PublishSettingsChanged();
    }
}
