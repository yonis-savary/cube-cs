using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Shop.Migrations;

public sealed class M2026_12_04_090000_CreateProduct : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("product", [
            ModelField.Id(),
            ModelField.String("name", 100).NotNull(),
            ModelField.Datetime("created_at"),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("product");
}
