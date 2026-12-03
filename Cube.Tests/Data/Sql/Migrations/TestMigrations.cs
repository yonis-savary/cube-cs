using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.Tests.Data.Sql.Migrations;

public sealed class M2026_01_01_000000_CreateSupplier : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("supplier", [ModelField.Id(), ModelField.String("name", 100).NotNull()]);

    public override void Down(Plan plan, Database database) => plan.DropTable("supplier");
}

public sealed class M2026_01_02_000000_CreateWarehouse : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("warehouse", [ModelField.Id(), ModelField.String("city", 100), ModelField.Integer("supplier_id").References<Supplier>("id").OnDeleteCascade()]);

    public override void Down(Plan plan, Database database) => plan.DropTable("warehouse");
}

public sealed class LegacyCreateCarrier : Migration
{
    public override string Name => "2025_12_01_120000_create_carrier.php";

    public override void Up(Plan plan, Database database) => plan.Create("carrier");

    public override void Down(Plan plan, Database database) => plan.DropTable("carrier");
}

public sealed class M2026_01_03_000000_FillCarrier : RawSqlMigration
{
    protected override string UpScript => "INSERT INTO carrier (id) VALUES (1)";

    protected override string DownScript => "DELETE FROM carrier";
}

public sealed class M2026_01_04_000000_InvalidForeignKey : Migration
{
    public override void Up(Plan plan, Database database)
    {
        plan.Create("courier");
        plan.AddColumn("courier", ModelField.Integer("depot_id").References("depot", "id"));
    }
}

public sealed class M2026_01_05_000000_FailingInsert : Migration
{
    public override void Up(Plan plan, Database database)
    {
        plan.Create("courier");
        database.Exec("INSERT INTO depot (id) VALUES (1)");
    }
}
