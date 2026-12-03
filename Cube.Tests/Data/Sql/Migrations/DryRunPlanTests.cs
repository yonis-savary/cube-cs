using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations.Plans;

namespace Cube.Tests.Data.Sql.Migrations;

public sealed class Supplier : Model<Supplier>, IModelDescriptor
{
    public static string Table => "supplier";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(ModelField.Id(), ModelField.String("name", 100));
}

public sealed class DryRunPlanTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Fact]
    public void RejectsWhatTheSchemaCannotTake()
    {
        var plan = new DryRunPlan(databases.Get(DatabaseDrivers.Sqlite));

        Assert.Throws<DryRunPlanException>(() => plan.DropTable("supplier"));
        Assert.Throws<DryRunPlanException>(() => plan.AddColumn("agency", ModelField.String("name")));
        Assert.Throws<DryRunPlanException>(() => plan.DropColumn("agency", "country"));
        Assert.Throws<DryRunPlanException>(() => plan.AddColumn("supplier", ModelField.String("name")));
        Assert.Throws<DryRunPlanException>(() => plan.RenameTable("agency", "product"));
        Assert.Throws<DryRunPlanException>(() => plan.AddUniqueIndex("agency", "name", "country"));
        Assert.Throws<DryRunPlanException>(() => plan.Create("agency"));
    }

    [Fact]
    public void FollowsTheTablesAndColumnsItChanges()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        var plan = new DryRunPlan(database);

        plan.Create("supplier", [ModelField.Id(), ModelField.String("name", 100)]);
        plan.RenameTable("supplier", "vendor");
        plan.AddColumn("vendor", ModelField.String("city"));
        plan.RenameField("agency", "city", "town");
        plan.AddColumn("agency", ModelField.String("city"));
        plan.DropTable("product");
        plan.Create("product");

        Assert.Throws<DryRunPlanException>(() => plan.AddColumn("supplier", ModelField.String("city")));
        Assert.Throws<DryRunPlanException>(() => plan.DropColumn("agency", "country"));
        Assert.Throws<DryRunPlanException>(() => plan.DropColumn("product", "name"));
        Assert.False(database.HasTable("supplier"));
        Assert.True(database.HasField("agency", "city"));
    }

    [Fact]
    public void ChecksForeignKeysAgainstTheSchemaThenTheModels()
    {
        var plan = new DryRunPlan(databases.Get(DatabaseDrivers.Sqlite));

        plan.AddColumn("product", ModelField.Integer("main_agency_id").References("agency", "id"));
        plan.AddColumn("product", ModelField.Integer("supplier_id").References<Supplier>("id"));

        var missing = Assert.Throws<DryRunPlanException>(() => plan.AddColumn("product", ModelField.Integer("carrier_id").References("carrier", "id")));
        Assert.Equal("product.carrier_id foreign key: carrier.id does not exist", missing.Message);
    }
}
