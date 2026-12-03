namespace Cube.Data.Sql.Queries;

public sealed class Limit
{
    public Limit(int? count = null, int? offset = null)
    {
        if (count is null && offset is null)
            throw new ArgumentException("A limit needs a count, an offset, or both");
        if (count < 0 || offset < 0)
            throw new ArgumentException($"A limit cannot be negative, got count [{count}] and offset [{offset}]");

        Count = count;
        Offset = offset;
    }

    public int? Count { get; }

    public int? Offset { get; }
}
