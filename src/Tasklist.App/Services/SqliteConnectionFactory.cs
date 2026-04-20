using Microsoft.Data.Sqlite;

namespace Tasklist.App.Services;

public sealed class SqliteConnectionFactory : ISqliteConnectionFactory
{
    private readonly AppPaths _appPaths;

    public SqliteConnectionFactory(AppPaths appPaths)
    {
        _appPaths = appPaths;
    }

    public SqliteConnection CreateConnection()
    {
        return new SqliteConnection($"Data Source={_appPaths.DatabasePath}");
    }
}
