using System.Text;
using Cube.Data.Models;

namespace Cube.Data.Sql.Migrations;

public abstract class SqlPlan(Database database) : Plan(database)
{
    protected abstract string AutoIncrementClause { get; }

    public override void Create(string table, IReadOnlyList<ModelField>? fields = null, string? additionalSql = null)
    {
        fields = fields is { Count: > 0 } ? fields : [ModelField.Id()];

        var definitions = fields
            .Select(field => $"{Quote(field.Name)} {GetColumnDefinition(field)}")
            .Concat(fields.Where(field => field.HasReference).Select(GetForeignKeyConstraint))
            .Append(additionalSql)
            .OfType<string>();

        Database.Exec($"CREATE TABLE {Quote(table)} ({string.Join(", ", definitions)})");
    }

    public override void AddColumn(string table, ModelField field)
    {
        Database.Exec($"ALTER TABLE {Quote(table)} ADD COLUMN {Quote(field.Name)} {GetColumnDefinition(field)}");

        if (field.HasReference)
            AddForeignKey(table, field.Name, field.ReferenceTable!, field.ReferenceField!, field.OnDelete);
    }

    public override void AddForeignKey(string table, string column, string foreignTable, string foreignColumn, OnDeleteBehavior? onDelete = null) =>
        Database.Exec($"ALTER TABLE {Quote(table)} ADD {GetForeignKeyConstraint(column, foreignTable, foreignColumn, onDelete)}");

    public override void DropTable(string table)
    {
        AssertTableExists(table);
        Database.Exec($"DROP TABLE {Quote(table)}");
    }

    public override void DropConstraint(string table, string constraint)
    {
        AssertTableExists(table);
        Database.Exec($"ALTER TABLE {Quote(table)} DROP CONSTRAINT {Quote(constraint)}");
    }

    public override void DropColumn(string table, string column)
    {
        AssertFieldExists(table, column);
        Database.Exec($"ALTER TABLE {Quote(table)} DROP COLUMN {Quote(column)}");
    }

    public override void AddUniqueIndex(string table, params IReadOnlyList<string> columns)
    {
        var index = $"idx_{table}_{string.Join("_", columns)}".ToLowerInvariant();
        Database.Exec($"CREATE UNIQUE INDEX {Quote(index)} ON {Quote(table)} ({string.Join(", ", columns.Select(Quote))})");
    }

    public override void RenameField(string table, string oldName, string newName) =>
        Database.Exec($"ALTER TABLE {Quote(table)} RENAME COLUMN {Quote(oldName)} TO {Quote(newName)}");

    public override void RenameTable(string oldName, string newName) =>
        Database.Exec($"ALTER TABLE {Quote(oldName)} RENAME TO {Quote(newName)}");

    protected string Quote(string identifier) => Database.Builder.Quote(identifier);

    protected virtual string GetColumnType(ModelField field) => field.Type switch
    {
        FieldType.String => field.Length is { } length ? $"VARCHAR({length})" : "TEXT",
        FieldType.Integer => "INTEGER",
        FieldType.Float => "FLOAT",
        FieldType.Boolean => "BOOLEAN",
        FieldType.Decimal => $"DECIMAL({field.DecimalDigits ?? 10},{field.DecimalScale ?? 5})",
        FieldType.Date => "DATE",
        FieldType.Datetime => "DATETIME",
        FieldType.Timestamp => "TIMESTAMP",
        FieldType.Json or FieldType.Jsonb => "JSON",
        _ => throw new ArgumentOutOfRangeException(nameof(field), field.Type, $"Field [{field.Name}] has no column type"),
    };

    protected virtual string GetColumnDefinition(ModelField field)
    {
        var definition = new StringBuilder(GetColumnType(field));

        if (field.IsPrimaryKey)
            definition.Append(" PRIMARY KEY");
        if (field.IsAutoIncrement)
            definition.Append(AutoIncrementClause);
        if (!field.IsNullable && !field.IsPrimaryKey)
            definition.Append(" NOT NULL");
        if (field.IsUnique && !field.IsPrimaryKey)
            definition.Append(" UNIQUE");
        if (field.HasDefault)
            definition.Append(" DEFAULT ").Append(GetDefaultExpression(field));

        return definition.ToString();
    }

    protected virtual string GetDefaultExpression(ModelField field) =>
        field.DefaultIsExpression
            ? (string)field.DefaultValue!
            : Database.Builder.Literal(field.Format(field.DefaultValue));

    protected string GetForeignKeyConstraint(ModelField field) =>
        GetForeignKeyConstraint(field.Name, field.ReferenceTable!, field.ReferenceField!, field.OnDelete);

    protected string GetForeignKeyConstraint(string column, string foreignTable, string foreignColumn, OnDeleteBehavior? onDelete) =>
        $"FOREIGN KEY ({Quote(column)}) REFERENCES {Quote(foreignTable)} ({Quote(foreignColumn)}){GetOnDeleteClause(onDelete)}";

    protected static string GetOnDeleteClause(OnDeleteBehavior? onDelete) => onDelete switch
    {
        OnDeleteBehavior.Cascade => " ON DELETE CASCADE",
        OnDeleteBehavior.SetNull => " ON DELETE SET NULL",
        _ => "",
    };

    protected void AssertTableExists(string table)
    {
        if (!Database.HasTable(table))
            throw new InvalidOperationException($"Could not find the [{table}] table in the database");
    }

    protected void AssertFieldExists(string table, string column)
    {
        if (!Database.HasField(table, column))
            throw new InvalidOperationException($"Could not find the [{table}.{column}] column in the database");
    }
}
