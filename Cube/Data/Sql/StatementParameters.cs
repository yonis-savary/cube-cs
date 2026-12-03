using System.Collections;

namespace Cube.Data.Sql;

public sealed class StatementParameters
{
    readonly List<object?> values = [];

    public IReadOnlyList<object?> Values => values;

    public string Bind(object? value)
    {
        if (!IsList(value))
        {
            values.Add(value);
            return SqlStatement.ParameterName(values.Count - 1);
        }

        var names = ((IEnumerable)value!).Cast<object?>().Select(Bind).ToArray();
        return names.Length == 0 ? "(NULL)" : $"({string.Join(", ", names)})";
    }

    public SqlStatement ToStatement(string sql) => new(sql, [.. values]);

    static bool IsList(object? value) => value is IEnumerable and not string and not byte[] and not IDictionary;
}
