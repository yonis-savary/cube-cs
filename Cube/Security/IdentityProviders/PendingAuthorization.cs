namespace Cube.Security.IdentityProviders;

public sealed record PendingAuthorization(string Url, string State, string? CodeVerifier = null);
