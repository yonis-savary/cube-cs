namespace Cube.Data.Sql.Queries;

public sealed class FieldComparison(string source, string sourceColumn, string @operator, string target, string targetColumn) : Condition
{
    public string Source { get; } = Identifier.AssertName(source);

    public string SourceColumn { get; } = Identifier.AssertColumn(sourceColumn);

    public string Operator { get; } = Identifier.AssertOperator(@operator);

    public string Target { get; } = Identifier.AssertName(target);

    public string TargetColumn { get; } = Identifier.AssertColumn(targetColumn);
}
