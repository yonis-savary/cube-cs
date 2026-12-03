using Cube.Data.Sql;

namespace Cube.Data.Models.Generation.Adapters;

public sealed class PostgresAdapter(Database database) : DatabaseAdapter(database)
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.Postgres;

    protected override IEnumerable<string> ListTables() =>
        Database.Query("SELECT table_name FROM information_schema.tables WHERE table_schema = current_schema() AND table_type = 'BASE TABLE'")
            .Select(row => Text(row["table_name"])!);

    protected override IReadOnlyList<ForeignKey> ListForeignKeys(string table) =>
        [.. Database.Query(
            """
            SELECT usage.column_name AS from_column, target.table_name AS to_table, target.column_name AS to_column, rules.delete_rule AS on_delete
            FROM information_schema.table_constraints AS constraints
            JOIN information_schema.key_column_usage AS usage
                ON usage.constraint_name = constraints.constraint_name AND usage.constraint_schema = constraints.constraint_schema
            JOIN information_schema.constraint_column_usage AS target
                ON target.constraint_name = constraints.constraint_name AND target.constraint_schema = constraints.constraint_schema
            JOIN information_schema.referential_constraints AS rules
                ON rules.constraint_name = constraints.constraint_name AND rules.constraint_schema = constraints.constraint_schema
            WHERE constraints.constraint_type = 'FOREIGN KEY' AND constraints.table_schema = current_schema() AND constraints.table_name = {}
            ORDER BY usage.ordinal_position
            """, table)
            .Select(row => new ForeignKey(Text(row["from_column"])!, Text(row["to_table"])!, Text(row["to_column"])!, ToOnDelete(row["on_delete"])))];

    protected override IReadOnlyList<ColumnDescription> ListColumns(string table) =>
        [.. Database.Query(
            """
            SELECT columns.column_name, columns.udt_name, columns.is_nullable, columns.column_default, columns.character_maximum_length,
                columns.numeric_precision, columns.numeric_scale, columns.is_generated, columns.is_identity,
                EXISTS (
                    SELECT 1
                    FROM information_schema.table_constraints AS constraints
                    JOIN information_schema.key_column_usage AS usage
                        ON usage.constraint_name = constraints.constraint_name AND usage.constraint_schema = constraints.constraint_schema
                    WHERE constraints.constraint_type = 'PRIMARY KEY' AND constraints.table_schema = columns.table_schema
                        AND constraints.table_name = columns.table_name AND usage.column_name = columns.column_name
                ) AS is_primary_key
            FROM information_schema.columns AS columns
            WHERE columns.table_schema = current_schema() AND columns.table_name = {}
            ORDER BY columns.ordinal_position
            """, table)
            .Select(row =>
            {
                var defaultValue = Text(row["column_default"]);
                var isSequence = defaultValue?.StartsWith("nextval(", StringComparison.OrdinalIgnoreCase) == true;
                var isExpression = !isSequence && IsDefaultExpression(defaultValue);

                return new ColumnDescription(
                    Text(row["column_name"])!,
                    Text(row["udt_name"]) ?? "",
                    Text(row["is_nullable"]) != "NO",
                    row["is_primary_key"] is true,
                    isSequence || Text(row["is_identity"]) == "YES",
                    !string.Equals(Text(row["is_generated"]), "NEVER", StringComparison.OrdinalIgnoreCase),
                    isSequence || isExpression || defaultValue is null ? null : UnquoteLiteral(defaultValue),
                    isExpression ? defaultValue : null,
                    Number(row["character_maximum_length"]),
                    Number(row["numeric_precision"]),
                    Number(row["numeric_scale"]));
            })];

    // A DECIMAL column is a numeric one to PostgreSQL
    protected override FieldType GetFieldType(string sqlType) =>
        sqlType.Equals("numeric", StringComparison.OrdinalIgnoreCase) ? FieldType.Decimal : base.GetFieldType(sqlType);

    // A literal comes back quoted ('text'::character varying), as a number or a boolean: anything else is computed by the database
    static bool IsDefaultExpression(string? defaultValue)
    {
        if (defaultValue is null || decimal.TryParse(defaultValue, System.Globalization.CultureInfo.InvariantCulture, out _))
            return false;

        var lower = defaultValue.ToLowerInvariant();
        return !defaultValue.StartsWith('\'') && !lower.StartsWith("null::", StringComparison.Ordinal) && lower is not ("true" or "false" or "null");
    }
}
