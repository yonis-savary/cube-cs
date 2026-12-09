using System.Data.Common;
using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Builders;
using Cube.Data.Sql.Migrations;
using Cube.Data.Sql.Migrations.Plans;
using Cube.Tests.Data.Models;

namespace Cube.Tests.Data.Sql.Migrations;

public sealed class PlanTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Theory]
    [InlineData(DatabaseDrivers.Sqlite, typeof(SqlitePlan))]
    [InlineData(DatabaseDrivers.MySql, typeof(MySqlPlan))]
    [InlineData(DatabaseDrivers.Postgres, typeof(PostgresPlan))]
    public void FindsThePlanOfItsDriver(string driver, Type expected)
    {
        Assert.IsType(expected, Plan.ForDatabase(databases.Get(driver)));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void CreatesATableWithItsConstraintsAndDefaults(string driver)
    {
        var database = databases.Get(driver);

        Plan.ForDatabase(database).Create("supplier", [
            ModelField.Id(),
            ModelField.String("name", 100).NotNull().Unique(),
            ModelField.String("note").Default("it's \\ fine"),
            ModelField.Boolean("active").NotNull().Default(true),
            ModelField.Decimal("rating", 4, 2).Default(2.5m),
            ModelField.Json("tags").Default(new[] { "new" }),
            ModelField.Datetime("created_at").NotNull().DefaultExpression("CURRENT_TIMESTAMP"),
            ModelField.Integer("agency_id").References<Agency>("id").OnDeleteCascade(),
        ]);

        database.Exec("INSERT INTO supplier (name) VALUES ({})", "Acme");
        var supplier = database.Query("SELECT * FROM supplier").Single();

        Assert.Equal("it's \\ fine", supplier["note"]);
        Assert.True(Convert.ToBoolean(supplier["active"]));
        Assert.Equal(2.5m, Convert.ToDecimal(supplier["rating"]));
        Assert.Equal(["new"], (List<object?>)ModelField.Json("tags").FromStorage(supplier["tags"])!);
        Assert.NotNull(supplier["created_at"]);
        Assert.ThrowsAny<DbException>(() => database.Exec("INSERT INTO supplier (name) VALUES ({})", "Acme"));
        Assert.ThrowsAny<DbException>(() => database.Exec("INSERT INTO supplier (name, agency_id) VALUES ({}, {})", "Globex", 42));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ATextWithoutLengthHoldsMoreThanSixtyFourKibibytes(string driver)
    {
        var database = databases.Get(driver);
        var body = new string('a', 100_000);

        Plan.ForDatabase(database).Create("letter", [ModelField.Id(), ModelField.String("body").NotNull()]);
        database.Exec("INSERT INTO letter (body) VALUES ({})", body);

        Assert.Equal(body, database.Query("SELECT body FROM letter").Single()["body"]);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AltersAColumnAndKeepsItsRows(string driver)
    {
        var database = databases.Get(driver);
        var plan = Plan.ForDatabase(database);
        plan.Create("supplier", [ModelField.Id(), ModelField.String("name", 50)]);
        database.Exec("INSERT INTO supplier (name) VALUES ({})", "Acme");

        plan.AlterColumn("supplier", "name", ModelField.String("label", 100).NotNull().Default("unnamed"));
        database.Exec("INSERT INTO supplier (id) VALUES ({})", 2);

        Assert.False(database.HasField("supplier", "name"));
        Assert.Equal(["Acme", "unnamed"], database.Query("SELECT label FROM supplier ORDER BY id").Select(row => row["label"]));
        Assert.ThrowsAny<DbException>(() => database.Exec("INSERT INTO supplier (label) VALUES (NULL)"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AddsAForeignKeyThatCascades(string driver)
    {
        var database = databases.Get(driver);
        var plan = Plan.ForDatabase(database);
        plan.Create("supplier", [ModelField.Id(), ModelField.String("name", 50)]);
        plan.Create("warehouse", [ModelField.Id(), ModelField.Integer("supplier_id")]);
        database.Exec("INSERT INTO supplier (name) VALUES ({})", "Acme");
        database.Exec("INSERT INTO warehouse (supplier_id) VALUES ({})", 1);

        plan.AddForeignKey("warehouse", "supplier_id", "supplier", "id", OnDeleteBehavior.Cascade);
        database.Exec("DELETE FROM supplier");

        Assert.Empty(database.Query("SELECT * FROM warehouse"));
        Assert.ThrowsAny<DbException>(() => database.Exec("INSERT INTO warehouse (supplier_id) VALUES ({})", 42));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AddsRenamesAndDropsColumns(string driver)
    {
        var database = databases.Get(driver);
        var plan = Plan.ForDatabase(database);

        plan.AddColumn("agency", ModelField.String("email", 100));
        plan.AddUniqueIndex("agency", "email");
        database.Exec("INSERT INTO agency (name, email) VALUES ({}, {})", "Lyon", "lyon@example.com");
        Assert.ThrowsAny<DbException>(() => database.Exec("INSERT INTO agency (name, email) VALUES ({}, {})", "Nantes", "lyon@example.com"));

        plan.RenameField("agency", "city", "town");
        plan.DropColumn("agency", "email");

        Assert.True(database.HasField("agency", "town"));
        Assert.False(database.HasField("agency", "city"));
        Assert.False(database.HasField("agency", "email"));
        Assert.Equal("Lyon", database.Query("SELECT name FROM agency").Single()["name"]);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AddsAColumnThatSqliteCannotAddInPlace(string driver)
    {
        var database = databases.Get(driver);
        database.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");

        Plan.ForDatabase(database).AddColumn("agency", ModelField.Datetime("opened_at").NotNull().DefaultExpression("CURRENT_TIMESTAMP"));

        Assert.NotNull(database.Query("SELECT opened_at FROM agency").Single()["opened_at"]);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void RenamesAndDropsTables(string driver)
    {
        var database = databases.Get(driver);
        var plan = Plan.ForDatabase(database);
        plan.Create("supplier");

        plan.RenameTable("supplier", "vendor");
        Assert.True(database.HasTable("vendor"));

        plan.DropTable("vendor");
        Assert.False(database.HasTable("vendor"));
        Assert.Throws<InvalidOperationException>(() => plan.DropTable("vendor"));
    }

    [Fact]
    public void ASqliteRebuildKeepsTheSequenceTheIndexesAndTheForeignKeys()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        var plan = Plan.ForDatabase(database);
        database.Exec("CREATE INDEX idx_agency_city ON agency (city)");
        database.Exec("INSERT INTO agency (name) VALUES ('Lyon'), ('Nantes'), ('Lille')");
        database.Exec("INSERT INTO product (name, agency_id) VALUES ('Desk', 1)");
        database.Exec("DELETE FROM agency WHERE id = 3");

        plan.AlterColumn("agency", "name", ModelField.String("name", 200).NotNull());
        database.Exec("INSERT INTO agency (name) VALUES ('Paris')");

        Assert.Equal(4L, database.Query("SELECT id FROM agency WHERE name = 'Paris'").Single()["id"]);
        Assert.Single(database.Query("SELECT name FROM sqlite_master WHERE name = 'idx_agency_city'"));
        Assert.Equal(1L, database.Query("PRAGMA foreign_keys").Single()["foreign_keys"]);

        database.Exec("DELETE FROM agency WHERE id = 1");
        Assert.Null(database.Query("SELECT agency_id FROM product").Single()["agency_id"]);
    }

    [Fact]
    public void ASqliteRebuildRefusesToRunInATransactionWhileForeignKeysAreEnforced()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        var plan = Plan.ForDatabase(database);

        var exception = Assert.Throws<InvalidOperationException>(() => database.Transaction(_ => plan.DropColumn("agency", "city")));

        Assert.Contains("foreign keys are enforced", exception.Message);
        Assert.True(database.HasField("agency", "city"));
    }

    [Fact]
    public void ASqlitePlanDropsAnIndexOrANamedConstraint()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        var plan = Plan.ForDatabase(database);
        plan.Create("supplier", [ModelField.Id(), ModelField.Integer("rating")], "CONSTRAINT positive_rating CHECK (rating > 0)");
        plan.AddUniqueIndex("supplier", "rating");

        plan.DropConstraint("supplier", "idx_supplier_rating");
        plan.DropConstraint("supplier", "positive_rating");
        database.Exec("INSERT INTO supplier (rating) VALUES (-1), (-1)");

        Assert.Equal(2, database.Query("SELECT * FROM supplier").Count);
        Assert.Throws<InvalidOperationException>(() => plan.DropConstraint("supplier", "positive_rating"));
    }

    [Fact]
    public void WritesLiteralsForEachEngine()
    {
        Assert.Equal("'it''s'", new SqliteBuilder().Literal("it's"));
        Assert.Equal(@"'a\\b'", new MySqlBuilder().Literal(@"a\b"));
        Assert.Equal(@"'a\b'", new PostgresBuilder().Literal(@"a\b"));
        Assert.Equal("TRUE", new PostgresBuilder().Literal(true));
        Assert.Equal("2.5", new MySqlBuilder().Literal(2.5m));
        Assert.Equal("'2026-03-01'", new PostgresBuilder().Literal(new DateOnly(2026, 3, 1)));
        Assert.Equal("'2026-03-01 12:30:00'", new PostgresBuilder().Literal(new DateTime(2026, 3, 1, 12, 30, 0, DateTimeKind.Utc)));
        Assert.Equal("NULL", new SqliteBuilder().Literal(null));
    }
}
