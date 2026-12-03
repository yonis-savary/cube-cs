using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;
using Cube.Data.Sql.Migrations.Plans;

namespace Cube.Tests.Data.Sql.Migrations;

public sealed class MigrationManagerTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    static readonly Migration[] Valid = [new M2026_01_02_000000_CreateWarehouse(), new LegacyCreateCarrier(), new M2026_01_01_000000_CreateSupplier(), new M2026_01_03_000000_FillCarrier()];

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AppliesThePendingMigrationsInNameOrder(string driver)
    {
        var database = databases.Get(driver);
        var manager = new MigrationManager(database, migrations: Valid);

        Assert.Equal(4, manager.ExecuteAllMigrations());
        Assert.Equal(0, manager.ExecuteAllMigrations());

        Assert.Equal(["2025_12_01_120000_create_carrier.php", "M2026_01_01_000000_CreateSupplier", "M2026_01_02_000000_CreateWarehouse", "M2026_01_03_000000_FillCarrier"], manager.ListDoneMigrations());
        Assert.True(database.HasField("warehouse", "supplier_id"));
        Assert.Single(database.Query("SELECT * FROM carrier"));
        Assert.Empty(manager.ListPendingMigrations());
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void RollsBackTheLastMigrations(string driver)
    {
        var database = databases.Get(driver);
        var manager = new MigrationManager(database, migrations: Valid);
        manager.ExecuteAllMigrations();

        Assert.Equal(2, manager.Rollback(2));

        Assert.Empty(database.Query("SELECT * FROM carrier"));
        Assert.False(database.HasTable("warehouse"));
        Assert.True(database.HasTable("supplier"));
        Assert.Equal(["2025_12_01_120000_create_carrier.php", "M2026_01_01_000000_CreateSupplier"], manager.ListDoneMigrations());
        Assert.Throws<ArgumentOutOfRangeException>(() => manager.Rollback(0));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AMigrationThatFailsItsDryRunAppliesNothing(string driver)
    {
        var database = databases.Get(driver);
        var manager = new MigrationManager(database, migrations: [new M2026_01_01_000000_CreateSupplier(), new M2026_01_04_000000_InvalidForeignKey()]);

        var exception = Assert.Throws<FailedMigrationException>(() => manager.ExecuteAllMigrations());

        Assert.Equal("M2026_01_04_000000_InvalidForeignKey", exception.Migration);
        Assert.IsType<DryRunPlanException>(exception.InnerException);
        Assert.IsType<M2026_01_04_000000_InvalidForeignKey>(manager.LastErrorMigration);
        Assert.False(database.HasTable("courier"));
        Assert.Equal(["M2026_01_01_000000_CreateSupplier"], manager.ListDoneMigrations());
    }

    // MySQL commits a transaction before any schema change: only the other engines can roll a migration back
    [Theory]
    [InlineData(DatabaseDrivers.Sqlite)]
    [InlineData(DatabaseDrivers.Postgres)]
    public void AMigrationThatFailsIsRolledBack(string driver)
    {
        var database = databases.Get(driver);
        var manager = new MigrationManager(database, migrations: [new M2026_01_05_000000_FailingInsert()]);

        Assert.Throws<FailedMigrationException>(() => manager.ExecuteAllMigrations());

        Assert.False(database.HasTable("courier"));
        Assert.Empty(manager.ListDoneMigrations());
    }

    [Fact]
    public void RefusesToRollBackAMigrationItCannotFind()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        new MigrationManager(database, migrations: [new LegacyCreateCarrier()]).ExecuteAllMigrations();

        var exception = Assert.Throws<InvalidOperationException>(() => new MigrationManager(database, migrations: []).Rollback());

        Assert.Contains("2025_12_01_120000_create_carrier.php", exception.Message);
    }

    [Fact]
    public void DiscoversTheClassesExtendingMigration()
    {
        var manager = new MigrationManager(databases.Get(DatabaseDrivers.Sqlite));
        var names = manager.Migrations.Select(migration => migration.Name).ToList();

        Assert.Contains("M2026_01_05_000000_FailingInsert", names);
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Equal("2025_12_01_120000_create_carrier.php", names[0]);
    }

    [Fact]
    public void RefusesTwoMigrationsWithTheSameName()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new MigrationManager(databases.Get(DatabaseDrivers.Sqlite), migrations: [new LegacyCreateCarrier(), new LegacyCreateCarrier()]));

        Assert.Contains("2025_12_01_120000_create_carrier.php", exception.Message);
    }

    [Fact]
    public void CreatesAMigrationFileNamedAfterItsTime()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"cube-{Guid.NewGuid():N}");
        try
        {
            var path = MigrationManager.CreateMigration("CreateCourier", directory, "App.Migrations", new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc));
            var content = File.ReadAllText(path);

            Assert.Equal("M2026_03_01_120000_CreateCourier.cs", Path.GetFileName(path));
            Assert.Contains("namespace App.Migrations;", content);
            Assert.Contains("public sealed class M2026_03_01_120000_CreateCourier : Migration", content);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
