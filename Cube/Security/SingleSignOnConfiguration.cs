using Cube.Env.Configuration;
using Cube.Security.IdentityProviders;

namespace Cube.Security;

public sealed class SingleSignOnConfiguration(params IEnumerable<AuthorizationCodeProvider> providers) : ConfigurationElement<SingleSignOnConfiguration>
{
    public IReadOnlyList<AuthorizationCodeProvider> Providers { get; } = [.. providers];
}
