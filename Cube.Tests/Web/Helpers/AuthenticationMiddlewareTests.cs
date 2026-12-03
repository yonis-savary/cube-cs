using Cube.Web.Helpers;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Web.Helpers;

public sealed class StaffOnly : AuthenticationMiddleware<StaffOnly>
{
    public static string[] Permissions { get; set; } = [];

    public override IEnumerable<string> GetUserPermissions() => Permissions;

    public override Response GetErrorResponse(IReadOnlyList<string> missingPermissions) =>
        Response.Forbidden($"Missing {string.Join(", ", missingPermissions)}");
}

public class AuthenticationMiddlewareTests
{
    static Router GuardedRouter()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/catalog", () => "catalog"));
        StaffOnly.Guard(["products.read"], guarded =>
        {
            guarded.AddRoutes(Route.Get("/products", () => "products"));
            StaffOnly.Guard(["products.write"], nested => nested.AddRoutes(Route.Post("/products", () => "created")), guarded);
        }, router);

        return router;
    }

    [Theory]
    [InlineData("GET", "/catalog", new string[0], 200, "\"catalog\"")]
    [InlineData("GET", "/products", new string[0], 403, "Missing products.read")]
    [InlineData("GET", "/products", new[] { "products.read" }, 200, "\"products\"")]
    [InlineData("POST", "/products", new[] { "products.read" }, 403, "Missing products.write")]
    [InlineData("POST", "/products", new[] { "products.write" }, 403, "Missing products.read")]
    [InlineData("POST", "/products", new[] { "products.read", "products.write" }, 200, "\"created\"")]
    public async Task AGuardAddsItsPermissionsToTheOuterOnes(string method, string path, string[] permissions, int status, string body)
    {
        StaffOnly.Permissions = permissions;

        var response = await GuardedRouter().Route(new Request(method, path));

        Assert.Equal((status, body), (response.Status, response.Body));
    }
}
