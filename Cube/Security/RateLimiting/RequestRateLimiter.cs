using System.Net;
using System.Net.Sockets;
using Cube.Web.Http;

namespace Cube.Security.RateLimiting;

public abstract class RequestRateLimiter : RateLimiter
{
    public RateLimit AttemptRequest(Request request, int cost = 1) => Attempt(KeyOf(request), cost);

    public Task<RateLimit> AttemptRequestAsync(Request request, int cost = 1) => AttemptAsync(KeyOf(request), cost);

    // A request without a client address shares one counter with every other
    protected virtual string KeyOf(Request request) => request.GetClientIp() is { } ip ? KeyOfAddress(ip) : "no-address";

    // An IPv6 client is usually given a whole /64, inside which it can rotate addresses at will
    static string KeyOfAddress(string ip)
    {
        if (!IPAddress.TryParse(ip, out var address) || address.AddressFamily != AddressFamily.InterNetworkV6)
            return ip;

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }
}
