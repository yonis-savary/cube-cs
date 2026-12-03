using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.IntegrationApp.Migrations;

public sealed class M2026_12_01_090000_CreateCustomer : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("customer", [
            ModelField.Id(),
            ModelField.String("email", 200).NotNull().Unique(),
            ModelField.String("name", 100).NotNull(),
            ModelField.String("password", 100).NotNull(),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("customer");
}
