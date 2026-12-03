using System.Text.RegularExpressions;

namespace Cube.Data.Sql.Queries;

public static partial class Identifier
{
    public static readonly IReadOnlyList<string> Operators = ["=", "<>", "!=", "<", "<=", ">", ">=", "LIKE", "NOT LIKE", "ILIKE", "NOT ILIKE", "IN", "NOT IN", "IS", "IS NOT"];

    public static readonly IReadOnlyList<string> JoinTypes = ["LEFT", "RIGHT", "INNER", "CROSS", "FULL", "LEFT OUTER", "RIGHT OUTER", "FULL OUTER"];

    public static bool IsColumn(string column) => ColumnPattern().IsMatch(column);

    public static string AssertColumn(string column) =>
        IsColumn(column) ? column : throw new ArgumentException($"Invalid SQL column name [{column}], expected letters, digits and underscores");

    public static string AssertName(string name) =>
        NamePattern().IsMatch(name) ? name : throw new ArgumentException($"Invalid SQL table or alias name [{name}], expected letters, digits, underscores, '&' and '.'");

    public static string AssertOperator(string @operator) => AssertIn(@operator, Operators, "operator");

    public static string AssertJoinType(string type) => AssertIn(type, JoinTypes, "join type");

    static string AssertIn(string value, IReadOnlyList<string> accepted, string kind)
    {
        var normalized = value.Trim().ToUpperInvariant();
        return accepted.Contains(normalized)
            ? normalized
            : throw new ArgumentException($"Invalid SQL {kind} [{value}], expected one of {string.Join(", ", accepted)}");
    }

    // A relation path joins names with "&" (product&category), a selected field alias adds ".column"
    [GeneratedRegex(@"^[A-Za-z0-9_$&.]+$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_$]*$")]
    private static partial Regex ColumnPattern();
}
