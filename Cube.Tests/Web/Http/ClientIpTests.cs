using System.Net;
using Cube.Env.Configuration;
using Cube.Web.Http;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;

namespace Cube.Tests.Web.Http;

public class ClientIpTests
{
    static readonly RouterConfiguration BehindProxies = new(trustedProxies: ["10.0.0.0/8", "192.168.1.10", "fd00::/8"]);

    [Theory]
    [InlineData("203.0.113.7", null, "203.0.113.7")]
    [InlineData("203.0.113.7", "198.51.100.1", "203.0.113.7")]
    [InlineData("10.0.0.2", "198.51.100.1", "198.51.100.1")]
    [InlineData("10.0.0.2", "198.51.100.1, 10.1.1.1", "198.51.100.1")]
    [InlineData("10.0.0.2", "6.6.6.6, 198.51.100.1, 192.168.1.10", "198.51.100.1")]
    [InlineData("10.0.0.2", "not-an-ip", "10.0.0.2")]
    [InlineData("fd00::1", "2001:db8::5", "2001:db8::5")]
    [InlineData(null, "198.51.100.1", null)]
    public void ReadsTheForwardedAddressOnlyFromTrustedProxies(string? ip, string? forwardedFor, string? client)
    {
        var request = new Request("GET", "/", headers: forwardedFor is null ? null : new Dictionary<string, string> { ["X-Forwarded-For"] = forwardedFor }, ip: ip);

        Assert.Equal(client, request.GetClientIp(BehindProxies));
    }

    [Theory]
    [InlineData("10.0.0.2", true)]
    [InlineData("203.0.113.7", false)]
    [InlineData(null, false)]
    public void TheForwardedProtocolIsReadOnlyFromTrustedProxies(string? ip, bool secure)
    {
        var request = new Request("GET", "/", headers: new Dictionary<string, string> { ["X-Forwarded-Proto"] = "https" }, ip: ip);

        Assert.Equal(secure, Configuration.WithInstance(new Configuration(BehindProxies), () => request.IsSecure));
    }

    [Fact]
    public void AnInvalidTrustedProxyIsRefused()
    {
        var exception = Assert.Throws<ArgumentException>(() => new RouterConfiguration(trustedProxies: ["10.0.0.0/33"]));
        Assert.Contains("10.0.0.0/33", exception.Message);
    }

    [Fact]
    public async Task AnIpv4MappedAddressIsReadAsIpv4()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("127.0.0.1").MapToIPv6();

        Assert.Equal("127.0.0.1", (await Request.FromHttpContext(context)).Ip);
    }
}
