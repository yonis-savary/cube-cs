namespace Cube.Data.Models.Generation;

public sealed record ForeignKey(string Column, string ReferencedTable, string ReferencedColumn, OnDeleteBehavior? OnDelete = null);
