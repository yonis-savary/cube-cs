using Cube.Data.Models;

namespace Cube.Data.Sql.Migrations.Plans;

public sealed class MySqlPlan(Database database) : SqlPlan(database)
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.MySql;

    protected override string AutoIncrementClause => " AUTO_INCREMENT";

    public override void AlterColumn(string table, string column, ModelField newField)
    {
        AssertFieldExists(table, column);

        if (column != newField.Name)
            RenameField(table, column, newField.Name);

        Database.Exec($"ALTER TABLE {Quote(table)} MODIFY {Quote(newField.Name)} {GetColumnDefinition(newField)}");
    }

    // TEXT stops at 64 KiB on MySQL, where a text without length is unbounded on the other engines
    protected override string GetColumnType(ModelField field) =>
        field is { Type: FieldType.String, Length: null } ? "LONGTEXT" : base.GetColumnType(field);

    // MySQL refuses a literal default on a JSON or TEXT column, it only takes an expression
    protected override string GetDefaultExpression(ModelField field)
    {
        var expression = base.GetDefaultExpression(field);
        var takesOnlyAnExpression = !field.DefaultIsExpression && (field.HoldsJson || field is { Type: FieldType.String, Length: null });

        return takesOnlyAnExpression ? $"({expression})" : expression;
    }
}
