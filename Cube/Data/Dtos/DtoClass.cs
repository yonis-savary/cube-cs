using Cube.Data.Dtos.Types;

namespace Cube.Data.Dtos;

public sealed record DtoClass(string Name, IReadOnlyList<DtoProperty> Properties, DtoDirection Direction = DtoDirection.Output, string Namespace = "")
{
    public ClassType ToType() => new(Name, Namespace);
}
