using System.Net;
using Cube.Env.Configuration;

namespace Cube.Web.Routing;

public sealed class RouterConfiguration(
    bool loadControllers = true,
    IEnumerable<WebApi>? apis = null,
    IEnumerable<Type>? commonMiddlewares = null,
    string commonPrefix = "/",
    IReadOnlyDictionary<string, string>? securityHeaders = null,
    IEnumerable<string>? trustedProxies = null,
    long maxBodySize = RouterConfiguration.DefaultMaxBodySize) : ConfigurationElement<RouterConfiguration>
{
    public const long DefaultMaxBodySize = 4 * 1024 * 1024;

    public bool LoadControllers { get; } = loadControllers;

    public IReadOnlyList<WebApi> Apis { get; } = [.. apis ?? []];

    public IReadOnlyList<Type> CommonMiddlewares { get; } = RouterCallStack.AssertMiddlewares(commonMiddlewares ?? []);

    public string CommonPrefix { get; } = commonPrefix;

    public IReadOnlyDictionary<string, string> SecurityHeaders { get; } = securityHeaders ?? new Dictionary<string, string>();

    public IReadOnlyList<IPNetwork> TrustedProxies { get; } = [.. (trustedProxies ?? []).Select(ToNetwork)];

    public long MaxBodySize { get; } = maxBodySize > 0
        ? maxBodySize
        : throw new ArgumentOutOfRangeException(nameof(maxBodySize), maxBodySize, "The maximum body size must be a positive number of bytes");

    public bool IsTrustedProxy(string address) =>
        IPAddress.TryParse(address, out var parsed) && TrustedProxies.Any(network => network.Contains(parsed));

    static IPNetwork ToNetwork(string range)
    {
        if (IPNetwork.TryParse(range, out var network))
            return network;
        if (IPAddress.TryParse(range, out var address))
            return new IPNetwork(address, address.GetAddressBytes().Length * 8);

        throw new ArgumentException($"Trusted proxy [{range}] is neither an IP address nor a CIDR range such as 10.0.0.0/8 or fd00::/8");
    }
}
