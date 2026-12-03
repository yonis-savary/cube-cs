namespace Cube.Data.Sql.Queries;

public sealed class RawCondition(string expression) : Condition
{
    public string Expression { get; } = expression;
}
