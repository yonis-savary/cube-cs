using Cube.Env.Configuration;
using Cube.Security.Providers;

namespace Cube.Security;

public sealed class AuthenticationConfiguration(IAuthenticationProvider provider) : ConfigurationElement<AuthenticationConfiguration>
{
    public IAuthenticationProvider Provider { get; } = provider;
}
