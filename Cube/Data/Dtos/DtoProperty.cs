using Cube.Data.Dtos.Types;

namespace Cube.Data.Dtos;

public sealed record DtoProperty(string Key, DtoType Type, bool IsNullable, bool IsRequired);
