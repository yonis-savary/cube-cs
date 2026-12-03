using Cube.Data.Dtos.Types;

namespace Cube.Data.Dtos.Client;

public sealed record ClientOperation(
    string Name,
    string Method,
    string Path,
    IReadOnlyList<(string Placeholder, DtoType Type)> PathParameters,
    DtoType? Request,
    bool RequestInQuery,
    bool RequestRequired,
    IReadOnlyList<DtoProperty> QueryParameters,
    DtoType? Response,
    IReadOnlyList<string> Security,
    IReadOnlyDictionary<string, string> QueryDelimiters);
