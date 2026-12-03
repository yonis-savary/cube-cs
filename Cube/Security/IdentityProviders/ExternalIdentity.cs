namespace Cube.Security.IdentityProviders;

public sealed record ExternalIdentity(
    string Provider,
    string Id,
    string? Email = null,
    bool EmailVerified = false,
    string? Name = null,
    IReadOnlyDictionary<string, object?>? Raw = null);
