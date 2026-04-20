using Microsoft.Data.Sqlite;

namespace Tasklist.App.Services;

public interface ISqliteConnectionFactory
{
    SqliteConnection CreateConnection();
}
