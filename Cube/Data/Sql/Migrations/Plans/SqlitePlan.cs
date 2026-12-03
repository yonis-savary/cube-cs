using System.Globalization;
using Cube.Data.Models;

namespace Cube.Data.Sql.Migrations.Plans;

public sealed class SqlitePlan(Database database) : SqlPlan(database)
{
    public const string RebuildPrefix = "_cube_rebuild_";

    public override bool Supports(string driver) => driver == DatabaseDrivers.Sqlite;

    protected override string AutoIncrementClause => " AUTOINCREMENT";

    // PRAGMA foreign_keys is per connection and ignored inside a transaction: both must run on the same pinned connection
    public override T Transaction<T>(Func<Database, T> callback) => Database.WithConnection(database =>
    {
        var enforced = AreForeignKeysEnforced();
        database.Exec("PRAGMA foreign_keys = OFF");

        try
        {
            return base.Transaction(transaction =>
            {
                var value = callback(transaction);
                if (enforced)
                    AssertForeignKeysHold();

                return value;
            });
        }
        finally
        {
            if (enforced)
                database.Exec("PRAGMA foreign_keys = ON");
        }
    });

    public override void AddColumn(string table, ModelField field)
    {
        var definition = $"{Quote(field.Name)} {GetColumnDefinition(field)}{GetReferencesClause(field)}";

        if (!CanAddColumnInPlace(field))
        {
            Rebuild(table, definitions => definitions.AddColumn(definition));
            return;
        }

        Database.Exec($"ALTER TABLE {Quote(table)} ADD COLUMN {definition}");
    }

    // Like MySQL's MODIFY, the column keeps its uniqueness and its foreign key when the new field does not repeat them
    public override void AlterColumn(string table, string column, ModelField newField)
    {
        AssertFieldExists(table, column);

        if (column != newField.Name)
            RenameField(table, column, newField.Name);

        var foreignKeys = GetForeignKeyConstraints(table, newField.Name);

        Rebuild(table, definitions =>
        {
            var current = definitions.GetColumn(newField.Name);
            var definition = $"{Quote(newField.Name)} {GetColumnDefinition(newField)}";

            var keepsUniqueness = !newField.IsUnique && !newField.IsPrimaryKey && SqliteTableDefinition.HasKeyword(current, "UNIQUE");
            definitions.ReplaceColumn(newField.Name, keepsUniqueness ? $"{definition} UNIQUE" : definition);

            if (!SqliteTableDefinition.HasKeyword(current, "REFERENCES"))
                return;

            foreach (var foreignKey in foreignKeys)
                definitions.AddConstraint(foreignKey);
        });
    }

    public override void AddForeignKey(string table, string column, string foreignTable, string foreignColumn, OnDeleteBehavior? onDelete = null)
    {
        AssertFieldExists(table, column);

        var constraint = GetForeignKeyConstraint(column, foreignTable, foreignColumn, onDelete);
        Rebuild(table, definitions => definitions.AddConstraint(constraint));
    }

    // SQLite's DROP COLUMN refuses a unique or indexed column: the table is rebuilt without it, and its indexes dropped
    public override void DropColumn(string table, string column)
    {
        AssertFieldExists(table, column);
        Rebuild(table, definitions => definitions.RemoveColumn(column), column);
    }

    // SQLite has no DROP CONSTRAINT: the name is looked for among the indexes, then the named table constraints
    public override void DropConstraint(string table, string constraint)
    {
        AssertTableExists(table);

        var isIndex = Database.Query("SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = {} AND name = {}", table, constraint).Count > 0;
        if (isIndex)
        {
            Database.Exec($"DROP INDEX {Quote(constraint)}");
            return;
        }

        if (!GetTableDefinition(table).RemoveNamedConstraint(constraint))
            throw new InvalidOperationException($"Could not find the [{constraint}] constraint on the [{table}] table");

        Rebuild(table, definitions => definitions.RemoveNamedConstraint(constraint));
    }

    // ADD COLUMN refuses these definitions, at least on a table holding rows
    static bool CanAddColumnInPlace(ModelField field) =>
        !field.IsUnique
            && !field.IsPrimaryKey
            && !(field.HasDefault && field.DefaultIsExpression)
            && (field.IsNullable || field.HasDefault)
            && !(field.HasReference && field.DefaultValue is not null);

    void Rebuild(string table, Action<SqliteTableDefinition> transform, string? droppedColumn = null)
    {
        AssertTableExists(table);

        if (!Database.IsInTransaction)
        {
            Transaction(_ => CopyTable(table, transform, droppedColumn));
            return;
        }

        if (AreForeignKeysEnforced())
            throw new InvalidOperationException($"Cannot rebuild the [{table}] table in a transaction while foreign keys are enforced: SQLite would cascade its deletion to the rows referencing it. Run it in a migration, or outside of any transaction");

        CopyTable(table, transform, droppedColumn);
    }

    void CopyTable(string table, Action<SqliteTableDefinition> transform, string? droppedColumn)
    {
        var definition = GetTableDefinition(table);
        transform(definition);

        var temporary = RebuildPrefix + table;
        var dependents = Database.Query("SELECT type, sql FROM sqlite_master WHERE type IN ('index', 'trigger') AND tbl_name = {} AND sql IS NOT NULL", table);
        var sequence = GetSequence(table);
        var oldColumns = ListStoredColumns(table);

        Database.Exec(definition.ToSql(Quote(temporary)));

        var columns = string.Join(", ", ListStoredColumns(temporary).Where(oldColumns.Contains).Select(Quote));
        if (columns.Length > 0)
            Database.Exec($"INSERT INTO {Quote(temporary)} ({columns}) SELECT {columns} FROM {Quote(table)}");

        Database.Exec($"DROP TABLE {Quote(table)}");
        RenameWithoutRewritingReferences(temporary, table);

        foreach (var dependent in dependents)
        {
            var sql = (string)dependent["sql"]!;
            var namesTheDroppedColumn = (string)dependent["type"]! == "index" && droppedColumn is not null && SqliteTableDefinition.Mentions(sql, droppedColumn);
            if (namesTheDroppedColumn)
                continue;

            Database.Exec(sql);
        }

        if (sequence is { } value)
            RestoreSequence(table, value);
    }

    // Out of legacy mode, a rename checks every view and trigger against the schema, where the table they read is missing until the rename completes
    void RenameWithoutRewritingReferences(string from, string to)
    {
        var legacy = Convert.ToInt64(Database.Query("PRAGMA legacy_alter_table")[0]["legacy_alter_table"], CultureInfo.InvariantCulture);
        Database.Exec("PRAGMA legacy_alter_table = ON");

        try
        {
            RenameTable(from, to);
        }
        finally
        {
            Database.Exec($"PRAGMA legacy_alter_table = {legacy}");
        }
    }

    SqliteTableDefinition GetTableDefinition(string table)
    {
        var sql = Database.Query("SELECT sql FROM sqlite_master WHERE type = 'table' AND name = {}", table).FirstOrDefault()?["sql"] as string
            ?? throw new InvalidOperationException($"Could not find the [{table}] table in the database");

        return SqliteTableDefinition.FromSql(sql);
    }

    List<string> ListStoredColumns(string table) =>
        [.. Database.Query("SELECT name FROM pragma_table_xinfo({}) WHERE hidden = 0", table).Select(row => (string)row["name"]!)];

    List<string> GetForeignKeyConstraints(string table, string column) =>
        [.. Database.Query("SELECT * FROM pragma_foreign_key_list({}) WHERE \"from\" = {} ORDER BY id, seq", table, column)
            .Select(foreignKey => string.Concat(
                $"FOREIGN KEY ({Quote(column)}) REFERENCES {Quote((string)foreignKey["table"]!)}",
                foreignKey["to"] is string target ? $" ({Quote(target)})" : "",
                $" ON UPDATE {foreignKey["on_update"]} ON DELETE {foreignKey["on_delete"]}"))];

    string GetReferencesClause(ModelField field) => field.HasReference
        ? $" REFERENCES {Quote(field.ReferenceTable!)} ({Quote(field.ReferenceField!)}){GetOnDeleteClause(field.OnDelete)}"
        : "";

    // Copying the rows sets the sequence to the highest id left: an id deleted above it would be given again
    long? GetSequence(string table)
    {
        if (!Database.HasTable("sqlite_sequence"))
            return null;

        var sequence = Database.Query("SELECT seq FROM sqlite_sequence WHERE name = {}", table).FirstOrDefault()?["seq"];
        return sequence is null ? null : Convert.ToInt64(sequence, CultureInfo.InvariantCulture);
    }

    void RestoreSequence(string table, long sequence)
    {
        if (Database.Exec("UPDATE sqlite_sequence SET seq = {} WHERE name = {}", sequence, table) > 0)
            return;

        Database.Exec("INSERT INTO sqlite_sequence (name, seq) VALUES ({}, {})", table, sequence);
    }

    bool AreForeignKeysEnforced() =>
        Convert.ToInt64(Database.Query("PRAGMA foreign_keys").FirstOrDefault()?["foreign_keys"] ?? 0L, CultureInfo.InvariantCulture) == 1;

    void AssertForeignKeysHold()
    {
        var violations = Database.Query("PRAGMA foreign_key_check");
        if (violations.Count == 0)
            return;

        var first = violations[0];
        throw new InvalidOperationException($"{violations.Count} row(s) reference a missing row, the first one being [{first["table"]}] row [{first["rowid"]}] towards the [{first["parent"]}] table");
    }
}
