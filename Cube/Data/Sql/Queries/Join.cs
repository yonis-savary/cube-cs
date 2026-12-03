namespace Cube.Data.Sql.Queries;

public sealed class Join(string type, string table, string? alias = null, FieldComparison? condition = null)
{
    public string Type { get; } = Identifier.AssertJoinType(type);

    public string Table { get; } = Identifier.AssertName(table);

    public string? Alias { get; } = alias is null ? null : Identifier.AssertName(alias);

    public FieldComparison? Condition { get; } = condition;
}
