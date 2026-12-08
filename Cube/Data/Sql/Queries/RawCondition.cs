namespace Cube.Data.Sql.Queries;

public sealed class RawCondition(string expression, IReadOnlyList<object?> values) : Condition
{
    public string Expression { get; } = expression;

    public IReadOnlyList<object?> Values { get; } = values;
}
