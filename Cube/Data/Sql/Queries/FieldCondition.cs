namespace Cube.Data.Sql.Queries;

public sealed class FieldCondition(string? table, string column, string @operator, object? value) : Condition
{
    public string? Table { get; } = table is null ? null : Identifier.AssertName(table);

    public string Column { get; } = Identifier.AssertColumn(column);

    public string Operator { get; } = Identifier.AssertOperator(@operator);

    public object? Value { get; } = value;
}
