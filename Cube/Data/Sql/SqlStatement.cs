namespace Cube.Data.Sql;

public sealed record SqlStatement(string Sql, IReadOnlyList<object?> Parameters)
{
    public static string ParameterName(int index) => $"@p{index}";
}
