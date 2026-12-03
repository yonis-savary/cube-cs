using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.IntegrationApp.Migrations;

public sealed class M2026_12_01_090100_CreateProduct : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("product", [
            ModelField.Id(),
            ModelField.String("name", 100).NotNull().Unique(),
            ModelField.Decimal("price", 10, 2).NotNull(),
            ModelField.Integer("stock").NotNull().Default(0),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("product");
}
