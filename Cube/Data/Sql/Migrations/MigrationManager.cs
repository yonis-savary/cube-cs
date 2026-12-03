using System.Globalization;
using Cube.Data.Models;
using Cube.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Data.Sql.Migrations;

public sealed class MigrationManager
{
    readonly Database database;

    public MigrationManager(Database? database = null, MigrationManagerConfiguration? configuration = null, IEnumerable<Migration>? migrations = null)
    {
        this.database = database ?? Database.Instance;
        Configuration = configuration ?? MigrationManagerConfiguration.Resolve();
        Migrations = [.. (migrations ?? Bunch.FromExtends<Migration>()).OrderBy(migration => migration.Name, StringComparer.Ordinal)];

        var duplicate = Migrations.GroupBy(migration => migration.Name).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"Two migrations are named [{duplicate.Key}] ({string.Join(", ", duplicate.Select(migration => migration.GetType().FullName))}): a name identifies a migration in the [{Configuration.TableName}] table");
    }

    public MigrationManagerConfiguration Configuration { get; }

    public IReadOnlyList<Migration> Migrations { get; }

    public Exception? LastError { get; private set; }

    public Migration? LastErrorMigration { get; private set; }

    public static string CreateMigration(string name, string directory, string @namespace, DateTime? now = null)
    {
        now ??= DateTime.UtcNow;
        var className = $"M{now.Value.ToString("yyyy_MM_dd_HHmmss", CultureInfo.InvariantCulture)}_{name}";
        var path = Path.Combine(directory, $"{className}.cs");

        Directory.CreateDirectory(directory);
        File.WriteAllText(path, $$"""
            using Cube.Data.Models;
            using Cube.Data.Sql;
            using Cube.Data.Sql.Migrations;

            namespace {{@namespace}};

            public sealed class {{className}} : Migration
            {
                public override void Up(Plan plan, Database database)
                {
                }

                public override void Down(Plan plan, Database database)
                {
                }
            }

            """);

        return path;
    }

    public bool MigrationExists(string name) => Migrations.Any(migration => migration.Name == name);

    public void CreateMigrationTableIfInexistant()
    {
        if (database.HasTable(Configuration.TableName))
            return;

        Plan.ForDatabase(database).Create(Configuration.TableName, [
            ModelField.Id(),
            ModelField.String("name", 200).NotNull().Unique(),
            ModelField.Datetime("created_at").NotNull(),
        ]);
    }

    public bool MigrationWasMade(string name) =>
        Query.Select(Configuration.TableName).Where("name", name).Exists(database);

    public void MarkMigrationAsDone(string name) =>
        Query.Insert(Configuration.TableName).InsertField("name", "created_at").Values([name, DateTime.UtcNow]).Execute(database);

    public void MarkMigrationAsUndone(string name) =>
        Query.Delete(Configuration.TableName).Where("name", name).Execute(database);

    public IReadOnlyList<string> ListDoneMigrations()
    {
        CreateMigrationTableIfInexistant();
        return [.. Query.Select(Configuration.TableName).Order("id", "ASC").Fetch(database).Select(row => (string)row.Get("name")!)];
    }

    public IReadOnlyList<Migration> ListPendingMigrations()
    {
        var done = ListDoneMigrations().ToHashSet();
        return [.. Migrations.Where(migration => !done.Contains(migration.Name))];
    }

    public bool ExecuteMigration(Migration migration)
    {
        CreateMigrationTableIfInexistant();
        if (MigrationWasMade(migration.Name))
            return true;

        if (migration.Execute(Plan.ForDatabase(database), database) is { } error)
            return RecordFailure(migration, error);

        MarkMigrationAsDone(migration.Name);
        Logger.Instance.LogInformation("Migration {Migration} applied", migration.Name);
        return true;
    }

    public bool RevertMigration(Migration migration)
    {
        if (migration.Revert(Plan.ForDatabase(database), database) is { } error)
            return RecordFailure(migration, error);

        MarkMigrationAsUndone(migration.Name);
        Logger.Instance.LogInformation("Migration {Migration} rolled back", migration.Name);
        return true;
    }

    public int ExecuteAllMigrations()
    {
        var pending = ListPendingMigrations();
        if (pending.Count == 0)
            Logger.Instance.LogInformation("Nothing to migrate");

        foreach (var migration in pending)
        {
            if (!ExecuteMigration(migration))
                throw new FailedMigrationException(migration.Name, LastError!);
        }

        return pending.Count;
    }

    public int Rollback(int steps = 1)
    {
        if (steps < 1)
            throw new ArgumentOutOfRangeException(nameof(steps), steps, $"Cannot roll back {steps} migrations, expected at least 1");

        var names = ListDoneMigrations().Reverse().Take(steps).ToList();
        if (names.Count == 0)
            Logger.Instance.LogInformation("Nothing to roll back");

        foreach (var name in names)
        {
            var migration = Migrations.FirstOrDefault(candidate => candidate.Name == name)
                ?? throw new InvalidOperationException($"Cannot find the applied migration [{name}]: no class extending Migration answers this name");

            if (!RevertMigration(migration))
                throw new FailedMigrationException(migration.Name, LastError!);
        }

        return names.Count;
    }

    bool RecordFailure(Migration migration, Exception error)
    {
        LastError = error;
        LastErrorMigration = migration;
        Logger.Instance.LogError(error, "Failed migration {Migration}", migration.Name);
        return false;
    }
}
