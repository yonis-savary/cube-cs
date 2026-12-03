using Cube.Data.Sql;

namespace Cube.Data.Models.Generation.Adapters;

public sealed class MySqlAdapter(Database database) : DatabaseAdapter(database)
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.MySql;

    protected override IEnumerable<string> ListTables() =>
        Database.Query("SELECT TABLE_NAME AS name FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE'")
            .Select(row => Text(row["name"])!);

    protected override IReadOnlyList<ForeignKey> ListForeignKeys(string table) =>
        [.. Database.Query(
            """
            SELECT key_usage.COLUMN_NAME AS from_column, key_usage.REFERENCED_TABLE_NAME AS to_table, key_usage.REFERENCED_COLUMN_NAME AS to_column, rules.DELETE_RULE AS on_delete
            FROM information_schema.KEY_COLUMN_USAGE AS key_usage
            JOIN information_schema.REFERENTIAL_CONSTRAINTS AS rules
                ON rules.CONSTRAINT_SCHEMA = key_usage.CONSTRAINT_SCHEMA AND rules.CONSTRAINT_NAME = key_usage.CONSTRAINT_NAME
            WHERE key_usage.TABLE_SCHEMA = DATABASE() AND key_usage.TABLE_NAME = {} AND key_usage.REFERENCED_COLUMN_NAME IS NOT NULL
            ORDER BY key_usage.ORDINAL_POSITION
            """, table)
            .Select(row => new ForeignKey(Text(row["from_column"])!, Text(row["to_table"])!, Text(row["to_column"])!, ToOnDelete(row["on_delete"])))];

    protected override IReadOnlyList<ColumnDescription> ListColumns(string table) =>
        [.. Database.Query(
            """
            SELECT COLUMN_NAME AS name, COLUMN_TYPE AS type, IS_NULLABLE AS nullable, COLUMN_DEFAULT AS default_value, COLUMN_KEY AS column_key, EXTRA AS extra
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = {}
            ORDER BY ORDINAL_POSITION
            """, table)
            .Select(row =>
            {
                var extra = Text(row["extra"])?.ToLowerInvariant() ?? "";
                var defaultValue = Text(row["default_value"]);
                var isGenerated = extra.Contains("virtual generated") || extra.Contains("stored generated");

                // DEFAULT_GENERATED marks a default expression (DEFAULT CURRENT_TIMESTAMP), not a generated column
                var isExpression = !isGenerated && extra.Contains("default_generated") && defaultValue is not null;

                return new ColumnDescription(
                    Text(row["name"])!,
                    Text(row["type"]) ?? "",
                    Text(row["nullable"]) != "NO",
                    Text(row["column_key"])?.Contains("PRI") == true,
                    extra.Contains("auto_increment"),
                    isGenerated,
                    isGenerated || isExpression ? null : defaultValue,
                    isExpression ? defaultValue : null);
            })];
}
