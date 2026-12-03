using Cube.Core;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;
using Cube.Tests.Data;
using Cube.Tests.Data.Sql.Migrations;

namespace Cube.Tests.Cli;

public sealed class DatabaseCommandsTests(TestDatabases databases) : IDisposable, IClassFixture<TestDatabases>
{
    readonly string directory = Path.Combine(Path.GetTempPath(), $"cube-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, true);
    }

    [Fact]
    public void MigratesThenGeneratesTheModels()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);

        var (status, output, _) = RunWith(database, [new M2026_01_01_000000_CreateSupplier()], "migrate", "-d", directory, "-n", "App.Models");

        Assert.Equal(0, status);
        Assert.True(database.HasTable("supplier"));
        Assert.Contains("Supplier.g.cs", output);
        Assert.Contains("namespace App.Models;", File.ReadAllText(Path.Combine(directory, "Supplier.g.cs")));
    }

    [Fact]
    public void SkipsTheGenerationWhenAsked()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);

        var (status, output, _) = RunWith(database, [new M2026_01_01_000000_CreateSupplier()], "migrate:migrate", "--skip-generation");

        Assert.Equal(0, status);
        Assert.Equal("", output);
        Assert.True(database.HasTable("supplier"));
    }

    [Fact]
    public void ReportsAFailedMigration()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);

        var (status, _, error) = RunWith(database, [new M2026_01_04_000000_InvalidForeignKey()], "migrate", "-s");

        Assert.Equal(1, status);
        Assert.Contains("Migration [M2026_01_04_000000_InvalidForeignKey] failed", error);
    }

    [Fact]
    public void RollsBackTheGivenSteps()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        Migration[] migrations = [new M2026_01_01_000000_CreateSupplier(), new M2026_01_02_000000_CreateWarehouse()];
        RunWith(database, migrations, "migrate", "-s");

        Assert.Equal(1, RunWith(database, migrations, "migrate:rollback", "--steps=none", "-s").Status);
        Assert.Equal(0, RunWith(database, migrations, "migrate:rollback", "--steps=2", "-s").Status);
        Assert.False(database.HasTable("supplier"));
    }

    [Fact]
    public void WritesAMigration()
    {
        var (status, output, _) = CommandLineTests.Run("make:migration", "CreateCourier", "-d", directory, "-n", "App.Migrations");

        Assert.Equal(0, status);
        var file = Assert.Single(Directory.GetFiles(directory));
        Assert.Matches(@"M\d{4}_\d{2}_\d{2}_\d{6}_CreateCourier\.cs$", file);
        Assert.Contains(file, output);
        Assert.Equal(1, CommandLineTests.Run("make:migration").Status);
        Assert.Equal(1, CommandLineTests.Run("make:migration", "Create-Courier").Status);
    }

    static (int Status, string Output, string Error) RunWith(Database database, IEnumerable<Migration> migrations, params string[] argv)
    {
        var injector = new Injector().Provide(new MigrationManager(database, migrations: migrations));
        return Database.WithInstance(database, () => Injector.WithInstance(injector, () => CommandLineTests.Run(argv)));
    }
}
