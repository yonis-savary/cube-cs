using Cube.Data.Models;
using Cube.Security.Providers;

namespace Cube.Tests.Security;

public sealed class TokenAuthentication() : ModelAuthentication(typeof(Customer)), IVerifiesBearerTokens
{
    public override IReadOnlyList<string> CredentialFields => ["password", "salt", "api_token"];

    public Model? UserByBearerToken(string token) =>
        Customer.FindWhere(new Dictionary<string, object?> { ["api_token"] = token });
}
