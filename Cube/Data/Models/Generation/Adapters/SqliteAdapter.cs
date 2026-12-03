using System.Text.RegularExpressions;
using Cube.Data.Sql;

namespace Cube.Data.Models.Generation.Adapters;

public sealed partial class SqliteAdapter(Database database) : DatabaseAdapter(database)
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.Sqlite;

    protected override IEnumerable<string> ListTables() =>
        Database.Query("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\'")
            .Select(row => (string)row["name"]!);

    protected override IReadOnlyList<ForeignKey> ListForeignKeys(string table) =>
        [.. Database.Query("SELECT * FROM pragma_foreign_key_list({}) ORDER BY id, seq", table)
            .Select(row => new ForeignKey((string)row["from"]!, (string)row["table"]!, Text(row["to"]) ?? "id", ToOnDelete(row["on_delete"])))];

    // hidden is 0 for a visible column, 2 and 3 for a virtual and a stored generated one
    protected override IReadOnlyList<ColumnDescription> ListColumns(string table)
    {
        var declaresAutoIncrement = Database.Query("SELECT sql FROM sqlite_master WHERE type = 'table' AND name = {}", table)
            .Any(row => AutoIncrementKeyword().IsMatch(Text(row["sql"]) ?? ""));

        return [.. Database.Query("SELECT * FROM pragma_table_xinfo({}) WHERE hidden IN (0, 2, 3) ORDER BY cid", table).Select(row =>
        {
            var isPrimaryKey = Number(row["pk"]) > 0;
            var defaultValue = Text(row["dflt_value"]);
            var isExpression = defaultValue is not null && (defaultValue.StartsWith('(') || TimeKeyword().IsMatch(defaultValue));

            return new ColumnDescription(
                (string)row["name"]!,
                Text(row["type"]) ?? "",
                Number(row["notnull"]) == 0,
                isPrimaryKey,
                isPrimaryKey && declaresAutoIncrement,
                Number(row["hidden"]) > 0,
                isExpression || defaultValue is null ? null : UnquoteLiteral(defaultValue),
                isExpression ? defaultValue : null);
        })];
    }

    [GeneratedRegex(@"\bAUTOINCREMENT\b", RegexOptions.IgnoreCase)]
    private static partial Regex AutoIncrementKeyword();

    [GeneratedRegex(@"^CURRENT_(TIMESTAMP|DATE|TIME)$", RegexOptions.IgnoreCase)]
    private static partial Regex TimeKeyword();
}
