using Cube.Data.Models;

namespace Cube.Data.Sql.Migrations.Plans;

public sealed class PostgresPlan(Database database) : SqlPlan(database)
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.Postgres;

    protected override string AutoIncrementClause => "";

    public override void AlterColumn(string table, string column, ModelField newField)
    {
        AssertFieldExists(table, column);

        if (column != newField.Name)
            RenameField(table, column, newField.Name);

        var alter = $"ALTER TABLE {Quote(table)} ALTER COLUMN {Quote(newField.Name)}";
        var isSerial = newField is { IsPrimaryKey: true, IsAutoIncrement: true };

        // SERIAL only exists in a column definition: an altered serial column keeps its sequence as its default
        Database.Exec($"{alter} TYPE {(isSerial ? "INTEGER" : GetColumnType(newField))}");
        Database.Exec(!newField.IsNullable && !newField.IsPrimaryKey ? $"{alter} SET NOT NULL" : $"{alter} DROP NOT NULL");

        if (newField.IsUnique && !newField.IsPrimaryKey)
            Database.Exec($"ALTER TABLE {Quote(table)} ADD UNIQUE ({Quote(newField.Name)})");
        if (newField.HasDefault)
            Database.Exec($"{alter} SET DEFAULT {GetDefaultExpression(newField)}");
        else if (!isSerial)
            Database.Exec($"{alter} DROP DEFAULT");
    }

    protected override string GetColumnType(ModelField field) => field switch
    {
        { IsPrimaryKey: true, IsAutoIncrement: true } => "SERIAL",
        { Type: FieldType.Datetime } => "TIMESTAMP",
        { Type: FieldType.Jsonb } => "JSONB",
        _ => base.GetColumnType(field),
    };
}
