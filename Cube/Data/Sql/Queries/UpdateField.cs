namespace Cube.Data.Sql.Queries;

public sealed class UpdateField(string table, string column, object? value)
{
    public string Table { get; } = Identifier.AssertName(table);

    public string Column { get; } = Identifier.AssertColumn(column);

    public object? Value { get; } = value;
}
