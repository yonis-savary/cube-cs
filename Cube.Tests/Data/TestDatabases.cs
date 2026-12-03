using Cube.Data.Sql;

namespace Cube.Tests.Data;

public sealed class TestDatabases : IDisposable
{
    static readonly string Password = Environment.GetEnvironmentVariable("CUBE_TEST_DATABASE_PASSWORD") ?? "root";

    readonly Dictionary<string, Database> databases = [];
    readonly Lock databasesLock = new();
    readonly string name = $"cube_test_{Guid.NewGuid():N}"[..24];

    public static bool ServicesEnabled => Environment.GetEnvironmentVariable("CUBE_TEST_DATABASES") == "1";

    public static TheoryData<string> Drivers => [DatabaseDrivers.Sqlite, DatabaseDrivers.MySql, DatabaseDrivers.Postgres];

    public Database Get(string driver)
    {
        if (driver != DatabaseDrivers.Sqlite && !ServicesEnabled)
            Assert.Skip($"The {driver} service is off: run `make test` to start it");

        lock (databasesLock)
        {
            if (!databases.TryGetValue(driver, out var database))
                databases[driver] = database = Create(driver);

            TestSchema.Reset(database);
            return database;
        }
    }

    public void Dispose()
    {
        foreach (var (driver, database) in databases)
        {
            database.Dispose();
            if (driver != DatabaseDrivers.Sqlite)
                Drop(driver);
        }
    }

    Database Create(string driver)
    {
        if (driver == DatabaseDrivers.Sqlite)
            return new Database();

        using (var server = Server(driver))
            server.Exec($"CREATE DATABASE {server.Builder.Quote(name)}");

        return new Database(driver, name, "127.0.0.1", Port(driver), User(driver), Password);
    }

    void Drop(string driver)
    {
        using var server = Server(driver);
        var suffix = driver == DatabaseDrivers.Postgres ? " WITH (FORCE)" : "";
        server.Exec($"DROP DATABASE IF EXISTS {server.Builder.Quote(name)}{suffix}");
    }

    static Database Server(string driver) =>
        new(driver, driver == DatabaseDrivers.Postgres ? "postgres" : null, "127.0.0.1", Port(driver), User(driver), Password);

    static int Port(string driver) => driver == DatabaseDrivers.MySql
        ? int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_MYSQL_PORT") ?? "9911")
        : int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_POSTGRES_PORT") ?? "9912");

    static string User(string driver) => driver == DatabaseDrivers.MySql ? "root" : "postgres";
}
