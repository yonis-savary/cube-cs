namespace Cube.Data.Models.Generation;

public sealed record TableSchema(string Name, IReadOnlyList<ModelField> Fields, string? PrimaryKey, IReadOnlyList<ForeignKey> ForeignKeys);
