namespace Cube.Data.Sql.Queries;

public sealed class ConditionGroup(IEnumerable<Condition> conditions) : Condition
{
    public IReadOnlyList<Condition> Conditions { get; } = [.. conditions];
}
