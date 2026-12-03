using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.IntegrationApp.Migrations;

public sealed class M2026_12_01_090200_CreatePurchase : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("purchase", [
            ModelField.Id(),
            ModelField.Integer("customer_id").NotNull().References("customer", "id").OnDeleteCascade(),
            ModelField.Integer("product_id").NotNull().References("product", "id"),
            ModelField.Integer("quantity").NotNull(),
            ModelField.String("status", 20).NotNull().Default("pending"),
            ModelField.Datetime("created_at").NotNull(),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("purchase");
}
