using Microsoft.Data.Sqlite;

namespace Tasklist.App.Services;

public sealed class DatabaseInitializer : IDatabaseInitializer
{
    private readonly ISqliteConnectionFactory _connectionFactory;

    public DatabaseInitializer(ISqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task InitializeAsync()
    {
        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS Projects (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Color TEXT NOT NULL,
                SortOrder INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL,
                SyncRevision INTEGER NOT NULL DEFAULT 0,
                UpdatedByDeviceId TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS Tasks (
                Id TEXT PRIMARY KEY,
                ProjectId TEXT NOT NULL,
                Title TEXT NOT NULL,
                Notes TEXT NOT NULL DEFAULT '',
                Status INTEGER NOT NULL,
                Priority INTEGER NOT NULL,
                DueAt TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL,
                SortOrder INTEGER NOT NULL,
                SyncRevision INTEGER NOT NULL DEFAULT 0,
                UpdatedByDeviceId TEXT NOT NULL DEFAULT '',
                FOREIGN KEY(ProjectId) REFERENCES Projects(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Settings (
                Id INTEGER PRIMARY KEY CHECK(Id = 1),
                EdgeSide INTEGER NOT NULL,
                BarWidth REAL NOT NULL,
                MenuTop REAL NULL,
                OpenMode INTEGER NOT NULL,
                LaunchOnStartup INTEGER NOT NULL,
                NotificationsEnabled INTEGER NOT NULL,
                HasCompletedFirstLaunch INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS InstalledPlugins (
                Id TEXT PRIMARY KEY,
                PluginId TEXT NOT NULL UNIQUE,
                Name TEXT NOT NULL,
                Version TEXT NOT NULL,
                TargetApp TEXT NOT NULL,
                InstallPath TEXT NOT NULL,
                PermissionsJson TEXT NOT NULL,
                InstalledAt TEXT NOT NULL,
                IsEnabled INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS SyncSettings (
                Id INTEGER PRIMARY KEY CHECK(Id = 1),
                DeviceId TEXT NOT NULL,
                DeviceName TEXT NOT NULL,
                SyncEnabled INTEGER NOT NULL,
                Port INTEGER NOT NULL,
                CertificatePfxBase64 TEXT NOT NULL,
                CertificatePassword TEXT NOT NULL,
                CurrentRevision INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS PairedPeers (
                DeviceId TEXT PRIMARY KEY,
                DeviceName TEXT NOT NULL,
                DeviceSecret TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                LastSeenAt TEXT NULL,
                LastSyncedRevision INTEGER NOT NULL DEFAULT 0,
                IsRevoked INTEGER NOT NULL DEFAULT 0
            );
            """;

        await command.ExecuteNonQueryAsync();
        await EnsureSettingsColumnsAsync(connection);
        await EnsureProjectColumnsAsync(connection);
        await EnsureTaskColumnsAsync(connection);

        await SeedDefaultsAsync(connection);
    }

    private static async Task EnsureSettingsColumnsAsync(SqliteConnection connection)
    {
        await AddSettingsColumnIfMissingAsync(
            connection,
            "ALTER TABLE Settings ADD COLUMN HasCompletedFirstLaunch INTEGER NOT NULL DEFAULT 0;");
        await AddSettingsColumnIfMissingAsync(
            connection,
            "ALTER TABLE Settings ADD COLUMN MenuTop REAL NULL;");
    }

    private static async Task AddSettingsColumnIfMissingAsync(SqliteConnection connection, string commandText)
    {
        var alterCommand = connection.CreateCommand();
        alterCommand.CommandText = commandText;

        try
        {
            await alterCommand.ExecuteNonQueryAsync();
        }
        catch (SqliteException exception) when (exception.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    private static async Task EnsureTaskColumnsAsync(SqliteConnection connection)
    {
        await AddTaskColumnIfMissingAsync(
            connection,
            "ALTER TABLE Tasks ADD COLUMN Priority INTEGER NOT NULL DEFAULT 1;");
        await AddTaskColumnIfMissingAsync(
            connection,
            "ALTER TABLE Tasks ADD COLUMN DueAt TEXT NULL;");
        await AddTaskColumnIfMissingAsync(
            connection,
            "ALTER TABLE Tasks ADD COLUMN DeletedAt TEXT NULL;");
        await AddTaskColumnIfMissingAsync(
            connection,
            "ALTER TABLE Tasks ADD COLUMN SyncRevision INTEGER NOT NULL DEFAULT 0;");
        await AddTaskColumnIfMissingAsync(
            connection,
            "ALTER TABLE Tasks ADD COLUMN UpdatedByDeviceId TEXT NOT NULL DEFAULT '';");
    }

    private static async Task AddTaskColumnIfMissingAsync(SqliteConnection connection, string commandText)
    {
        var alterCommand = connection.CreateCommand();
        alterCommand.CommandText = commandText;

        try
        {
            await alterCommand.ExecuteNonQueryAsync();
        }
        catch (SqliteException exception) when (exception.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    private static async Task EnsureProjectColumnsAsync(SqliteConnection connection)
    {
        await AddProjectColumnIfMissingAsync(
            connection,
            "ALTER TABLE Projects ADD COLUMN UpdatedAt TEXT NULL;");
        await AddProjectColumnIfMissingAsync(
            connection,
            "ALTER TABLE Projects ADD COLUMN DeletedAt TEXT NULL;");
        await AddProjectColumnIfMissingAsync(
            connection,
            "ALTER TABLE Projects ADD COLUMN SyncRevision INTEGER NOT NULL DEFAULT 0;");
        await AddProjectColumnIfMissingAsync(
            connection,
            "ALTER TABLE Projects ADD COLUMN UpdatedByDeviceId TEXT NOT NULL DEFAULT '';");

        var backfillUpdatedAt = connection.CreateCommand();
        backfillUpdatedAt.CommandText =
            """
            UPDATE Projects
            SET UpdatedAt = CreatedAt
            WHERE UpdatedAt IS NULL OR UpdatedAt = '';
            """;

        await backfillUpdatedAt.ExecuteNonQueryAsync();
    }

    private static async Task AddProjectColumnIfMissingAsync(SqliteConnection connection, string commandText)
    {
        var alterCommand = connection.CreateCommand();
        alterCommand.CommandText = commandText;

        try
        {
            await alterCommand.ExecuteNonQueryAsync();
        }
        catch (SqliteException exception) when (exception.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    private static async Task SeedDefaultsAsync(SqliteConnection connection)
    {
        var settings = connection.CreateCommand();
        settings.CommandText =
            """
            INSERT INTO Settings (Id, EdgeSide, BarWidth, MenuTop, OpenMode, LaunchOnStartup, NotificationsEnabled, HasCompletedFirstLaunch)
            SELECT 1, 0, 35, NULL, 0, 0, 1, 0
            WHERE NOT EXISTS (SELECT 1 FROM Settings WHERE Id = 1);
            """;

        await settings.ExecuteNonQueryAsync();

        var project = connection.CreateCommand();
        project.CommandText =
            """
            INSERT INTO Projects (Id, Name, Color, SortOrder, CreatedAt, UpdatedAt, DeletedAt, SyncRevision, UpdatedByDeviceId)
            SELECT $id, 'Inbox', '#3B82F6', 0, $createdAt, $createdAt, NULL, 0, ''
            WHERE NOT EXISTS (SELECT 1 FROM Projects);
            """;
        project.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        project.Parameters.AddWithValue("$createdAt", DateTimeOffset.UtcNow.ToString("O"));

        await project.ExecuteNonQueryAsync();
    }
}
