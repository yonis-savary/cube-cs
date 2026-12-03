namespace Cube.Data.Sql.Queries;

public sealed class Order
{
    public Order(string fieldOrAlias, string direction = "DESC", string? table = null)
    {
        var normalized = direction.Trim().ToUpperInvariant();
        Direction = normalized is "ASC" or "DESC"
            ? normalized
            : throw new ArgumentException($"SQL order direction must be either ASC or DESC, got [{direction}]");
        Table = table is null ? null : Identifier.AssertName(table);
        FieldOrAlias = table is null ? Identifier.AssertName(fieldOrAlias) : Identifier.AssertColumn(fieldOrAlias);
    }

    public string FieldOrAlias { get; }

    public string Direction { get; }

    public string? Table { get; }
}
