using System.Net;

namespace Cube.Web.Http.Client;

public static class IpAddresses
{
    // The IANA special-purpose registries: loopback, private, link-local, CGNAT, documentation, benchmarking, 6to4, multicast and reserved
    static readonly IPNetwork[] NonPublicNetworks = [.. new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24",
        "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
        "::/128", "::1/128", "100::/64", "2001::/23", "2001:db8::/32", "2002::/16", "fc00::/7", "fe80::/10", "ff00::/8",
    }.Select(network => IPNetwork.Parse(network))];

    // RFC 6052: the well-known NAT64 prefix carries an IPv4 address in its last 32 bits
    static readonly IPNetwork Nat64 = IPNetwork.Parse("64:ff9b::/96");

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            return IsPublic(address.MapToIPv4());
        if (Nat64.Contains(address))
            return IsPublic(new IPAddress(address.GetAddressBytes()[12..]));

        return !NonPublicNetworks.Any(network => network.Contains(address));
    }
}
