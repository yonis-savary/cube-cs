namespace Cube.Data.Dtos.Client;

public sealed record DtoClient(
    string? Url,
    IReadOnlyDictionary<string, ClientAuthentication> Authentications,
    IReadOnlyList<ClientOperation> Operations,
    IReadOnlyList<ServerVariable> ServerVariables);
