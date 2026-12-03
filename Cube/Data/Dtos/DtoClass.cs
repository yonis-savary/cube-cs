namespace Cube.Data.Dtos;

public sealed record DtoClass(string Name, IReadOnlyList<DtoProperty> Properties, DtoDirection Direction = DtoDirection.Output);
