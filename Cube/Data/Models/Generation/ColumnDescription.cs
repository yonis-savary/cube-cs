namespace Cube.Data.Models.Generation;

public sealed record ColumnDescription(
    string Name,
    string SqlType,
    bool IsNullable,
    bool IsPrimaryKey = false,
    bool IsAutoIncrement = false,
    bool IsGenerated = false,
    string? DefaultLiteral = null,
    string? DefaultExpression = null,
    int? Length = null,
    int? Digits = null,
    int? Scale = null);
