using Cube.Security;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Security;

public class CrossOriginProtectionTests
{
    static readonly CrossOriginProtection Protection = new(new CrossOriginProtectionConfiguration(["https://admin.shop.test/"]));

    static Request Request(string method, string? fetchSite = null, string? origin = null)
    {
        var headers = new Dictionary<string, string> { ["Host"] = "shop.test" };
        if (fetchSite is not null)
            headers["Sec-Fetch-Site"] = fetchSite;
        if (origin is not null)
            headers["Origin"] = origin;

        return new Request(method, "/orders", headers: headers);
    }

    [Theory]
    [InlineData("GET", "cross-site", "https://evil.test", true)]
    [InlineData("POST", "same-origin", null, true)]
    [InlineData("POST", "none", null, true)]
    [InlineData("POST", "cross-site", "https://evil.test", false)]
    [InlineData("DELETE", "same-site", "https://blog.shop.test", false)]
    [InlineData("PUT", "cross-site", "https://admin.shop.test", true)]
    [InlineData("POST", null, null, true)]
    [InlineData("POST", null, "https://shop.test", true)]
    [InlineData("PATCH", null, "https://evil.test", false)]
    [InlineData("POST", null, "null", false)]
    public void RefusesAStateChangingRequestFromAnotherSite(string method, string? fetchSite, string? origin, bool allowed) =>
        Assert.Equal(allowed, Protection.IsAllowed(Request(method, fetchSite, origin)));

    [Fact]
    public async Task ARefusedRequestNeverReachesItsRoute()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false, commonMiddlewares: [typeof(CrossOriginProtection)]));
        router.AddRoutes(Route.Post("/orders", () => "created"));

        var response = await router.Route(Request("POST", "cross-site", "https://evil.test"));

        Assert.Equal(StatusCode.Forbidden, response.Status);
    }
}
