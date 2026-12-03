namespace Cube.Data.Sql.Queries;

public sealed class OrSeparator : Condition
{
    public static OrSeparator Instance { get; } = new();

    OrSeparator()
    {
    }
}
