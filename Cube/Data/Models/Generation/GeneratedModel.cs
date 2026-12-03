namespace Cube.Data.Models.Generation;

public sealed record GeneratedModel(string Table, string ClassName, string Content)
{
    public string FileName => $"{ClassName}.g.cs";
}
