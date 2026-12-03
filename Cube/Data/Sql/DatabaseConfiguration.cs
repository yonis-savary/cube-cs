using Cube.Env.Configuration;

namespace Cube.Data.Sql;

public sealed class DatabaseConfiguration(
    string driver = DatabaseDrivers.Sqlite,
    string? database = "db.sqlite",
    string? host = null,
    int? port = null,
    string? user = null,
    string? password = null) : ConfigurationElement<DatabaseConfiguration>
{
    public string Driver { get; } = driver;

    public string? Database { get; } = database;

    public string? Host { get; } = host;

    public int? Port { get; } = port;

    public string? User { get; } = user;

    public string? Password { get; } = password;
}
