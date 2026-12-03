using Cube.Env.Configuration;

namespace Cube.Security;

public sealed class CrossOriginProtectionConfiguration(IEnumerable<string>? trustedOrigins = null) : ConfigurationElement<CrossOriginProtectionConfiguration>
{
    public IReadOnlySet<string> TrustedOrigins { get; } = (trustedOrigins ?? []).Select(origin => origin.TrimEnd('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
