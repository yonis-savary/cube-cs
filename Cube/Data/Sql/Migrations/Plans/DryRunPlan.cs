using Cube.Data.Models;

namespace Cube.Data.Sql.Migrations.Plans;

public sealed class DryRunPlan(Database database) : Plan(database)
{
    readonly Dictionary<string, TableState> tables = [];

    public override bool Supports(string driver) => false;

    public override void Create(string table, IReadOnlyList<ModelField>? fields = null, string? additionalSql = null)
    {
        if (TableExists(table))
            throw new DryRunPlanException($"Cannot create table {table}: it already exists");

        tables[table] = new TableState(null);
        foreach (var field in fields is { Count: > 0 } ? fields : [ModelField.Id()])
            AddColumn(table, field);
    }

    public override void DropTable(string table)
    {
        if (!TableExists(table))
            throw new DryRunPlanException($"Cannot drop table {table}: it does not exist");

        tables[table] = TableState.Absent;
    }

    public override void DropConstraint(string table, string constraint) => AssertTableExists(table);

    public override void DropColumn(string table, string column)
    {
        AssertColumnExists(table, column);
        State(table).Columns[column] = false;
    }

    public override void AlterColumn(string table, string column, ModelField newField)
    {
        AssertColumnExists(table, column);

        if (column != newField.Name)
            RenameField(table, column, newField.Name);
    }

    public override void AddColumn(string table, ModelField field)
    {
        AssertTableExists(table);
        if (ColumnExists(table, field.Name))
            throw new DryRunPlanException($"{table}.{field.Name} already exists");

        AssertReferenceExists(table, field);
        State(table).Columns[field.Name] = true;
    }

    public override void AddForeignKey(string table, string column, string foreignTable, string foreignColumn, OnDeleteBehavior? onDelete = null)
    {
        AssertColumnExists(table, column);
        AssertColumnExists(foreignTable, foreignColumn);
    }

    public override void AddUniqueIndex(string table, params IReadOnlyList<string> columns)
    {
        foreach (var column in columns)
            AssertColumnExists(table, column);
    }

    public override void RenameField(string table, string oldName, string newName)
    {
        AssertColumnExists(table, oldName);
        if (ColumnExists(table, newName))
            throw new DryRunPlanException($"Cannot rename {table}.{oldName}: {table}.{newName} already exists");

        var state = State(table);
        state.Columns[oldName] = false;
        state.Columns[newName] = true;
    }

    public override void RenameTable(string oldName, string newName)
    {
        AssertTableExists(oldName);
        if (TableExists(newName))
            throw new DryRunPlanException($"Cannot rename table {oldName}: table {newName} already exists");

        tables[newName] = State(oldName);
        tables[oldName] = TableState.Absent;
    }

    bool TableExists(string table) =>
        tables.TryGetValue(table, out var state) ? state.Exists : Database.HasTable(table);

    bool ColumnExists(string table, string column)
    {
        if (!TableExists(table))
            return false;

        var state = State(table);
        if (state.Columns.TryGetValue(column, out var exists))
            return exists;

        return state.DatabaseTable is { } databaseTable && Database.HasField(databaseTable, column);
    }

    TableState State(string table)
    {
        if (!tables.TryGetValue(table, out var state))
            tables[table] = state = new TableState(table);

        return state;
    }

    void AssertTableExists(string table)
    {
        if (!TableExists(table))
            throw new DryRunPlanException($"Table {table} not found");
    }

    void AssertColumnExists(string table, string column)
    {
        if (!ColumnExists(table, column))
            throw new DryRunPlanException($"Cannot find {table}.{column} column");
    }

    // A table no migration has created yet can still be described by the model that will map it
    void AssertReferenceExists(string table, ModelField field)
    {
        if (!field.HasReference)
            return;

        var referenceTable = field.ReferenceTable!;
        var referenceField = field.ReferenceField!;
        var exists = TableExists(referenceTable)
            ? ColumnExists(referenceTable, referenceField)
            : field.ReferenceModel is { } model && Model.Instanciate(model).HasField(referenceField);

        if (!exists)
            throw new DryRunPlanException($"{table}.{field.Name} foreign key: {referenceTable}.{referenceField} does not exist");
    }

    sealed class TableState(string? databaseTable)
    {
        public static TableState Absent => new(null) { Exists = false };

        public string? DatabaseTable { get; } = databaseTable;

        public bool Exists { get; private init; } = true;

        public Dictionary<string, bool> Columns { get; } = [];
    }
}
