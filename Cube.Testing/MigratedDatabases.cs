using System.Collections.Concurrent;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;
using Cube.Env.Logging;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cube.Testing;

// Migrating once per set of migrations, then copying the result, keeps a test from paying for every migration
static class MigratedDatabases
{
    static readonly ConcurrentDictionary<string, Lazy<Database>> templates = new();

    public static Database Create(IReadOnlyList<Migration> migrations)
    {
        var key = string.Join('\n', migrations.Select(migration => migration.Name).Order(StringComparer.Ordinal));
        var template = templates.GetOrAdd(key, _ => new Lazy<Database>(() => Migrate(migrations))).Value;

        var database = new Database();
        using var source = (SqliteConnection)template.OpenConnection();
        using var target = (SqliteConnection)database.OpenConnection();
        source.BackupDatabase(target);

        return database;
    }

    static Database Migrate(IReadOnlyList<Migration> migrations)
    {
        var database = new Database();
        Logger.WithInstance(new Logger(NullLoggerFactory.Instance), () =>
            new MigrationManager(database, migrations: migrations).ExecuteAllMigrations());

        return database;
    }
}
