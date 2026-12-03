namespace Cube.Data.Models;

public sealed class Row : Model
{
    static readonly IReadOnlyDictionary<string, ModelField> NoFields = new Dictionary<string, ModelField>();

    public override string GetTable() => throw new InvalidOperationException("A Row comes from a raw query: it has no table of its own, write through a Query instead");

    public override string? GetPrimaryKey() => null;

    public override IReadOnlyDictionary<string, ModelField> GetFields() => NoFields;

    protected override bool AllowsAnyField => true;
}
