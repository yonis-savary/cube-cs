using Cube.Core;
using Cube.Tests.Env.Logging;
using Cube.Web.Http;
using Cube.Web.Routing;
using Microsoft.Extensions.Logging;

namespace Cube.Tests.Web.Routing;

public class RouteTests
{
    static Response Callback(Request request) => Response.Ok();

    static IReadOnlyDictionary<string, string>? Match(string routePath, string requestPath) =>
        Route.Get(routePath, Callback).MatchPath(requestPath);

    [Fact]
    public void FactoriesSetTheMethods()
    {
        Assert.Equal(["GET"], Route.Get("/", Callback).Methods);
        Assert.Equal(["POST"], Route.Post("/", Callback).Methods);
        Assert.Equal(["PUT"], Route.Put("/", Callback).Methods);
        Assert.Equal(["PATCH"], Route.Patch("/", Callback).Methods);
        Assert.Equal(["DELETE"], Route.Delete("/", Callback).Methods);
        Assert.Equal(["OPTIONS"], Route.Options("/", Callback).Methods);
        Assert.Empty(Route.Any("/", Callback).Methods);
        Assert.Equal(["PUT", "PATCH"], new Route("/", Callback, ["put", "PATCH"]).Methods);
    }

    [Fact]
    public void AnEmptyMethodListAcceptsAnyMethod()
    {
        Assert.True(Route.Any("/", Callback).AcceptsMethod("DELETE"));
        Assert.True(Route.Get("/", Callback).AcceptsMethod("get"));
        Assert.False(Route.Get("/", Callback).AcceptsMethod("POST"));
    }

    [Fact]
    public void AGetRouteAcceptsHead()
    {
        Assert.True(Route.Get("/", Callback).AcceptsMethod("head"));
        Assert.False(Route.Post("/", Callback).AcceptsMethod("HEAD"));
        Assert.Equal(["GET"], Route.Get("/", Callback).Methods);
    }

    [Fact]
    public void ATrailingSlashDoesNotMatter()
    {
        Assert.Equal("/products", Route.Get("/products/", Callback).Path);
        Assert.Equal("/", Route.Get("/", Callback).Path);
        Assert.NotNull(Match("/products/", "/products"));
    }

    [Fact]
    public void PathsWithoutSlugCompareAsIs()
    {
        Assert.NotNull(Match("/products", "/products"));
        Assert.NotNull(Match("/café", "/caf%C3%A9"));
        Assert.Null(Match("/products", "/products/12"));
    }

    [Theory]
    [InlineData("/products/{int:id}", "/products/12", "12")]
    [InlineData("/products/{float:id}", "/products/1.5", "1.5")]
    [InlineData("/products/{hex:id}", "/products/0aF9", "0aF9")]
    [InlineData("/products/{uuid:id}", "/products/0b8e4c39-1f7b-4a8e-9c61-1d9e2a1f0b3c", "0b8e4c39-1f7b-4a8e-9c61-1d9e2a1f0b3c")]
    [InlineData("/products/{date:id}", "/products/2026-11-27", "2026-11-27")]
    [InlineData("/products/{time:id}", "/products/14:30:00", "14:30:00")]
    [InlineData("/products/{datetime:id}", "/products/2026-11-27%2014:30:00", "2026-11-27 14:30:00")]
    [InlineData("/products/{any:id}", "/products/a/b/c", "a/b/c")]
    [InlineData("/products/{id}", "/products/caf%C3%A9", "café")]
    [InlineData("/products/{id}", "/products/100%2541", "100%41")]
    [InlineData("/products/{[a-z]{2}:id}", "/products/fr", "fr")]
    public void SlugsMatchTheirFormat(string routePath, string requestPath, string expected)
    {
        Assert.Equal(expected, Match(routePath, requestPath)?["id"]);
    }

    [Theory]
    [InlineData("/products/{int:id}", "/products/abc")]
    [InlineData("/products/{[a-z]{2}:id}", "/products/fra")]
    [InlineData("/products/{id}", "/products/a%2Fb")]
    [InlineData("/products/{id}", "/products/a/b")]
    public void SlugsRefuseOtherValues(string routePath, string requestPath)
    {
        Assert.Null(Match(routePath, requestPath));
    }

    [Fact]
    public void SeveralSlugsAreGivenInPathOrder()
    {
        var slugs = Match("/agency/{int:agency}/user/{int:user}", "/agency/5/user/12");

        Assert.Equal(new Dictionary<string, string> { ["agency"] = "5", ["user"] = "12" }, slugs);
    }

    [Fact]
    public void ASlugPatternThatTimesOutDoesNotMatch()
    {
        var (logger, provider) = ListLoggerProvider.CreateLogger();
        IReadOnlyDictionary<string, string>? slugs = new Dictionary<string, string>();

        Scope.Run(() =>
        {
            Scope.Current.Provide(logger);
            slugs = Match("/tags/{(a+)+b:tag}", "/tags/" + new string('a', 64) + "!");
        });

        Assert.Null(slugs);
        Assert.Equal(LogLevel.Warning, Assert.Single(provider.Lines).Level);
    }

    [Fact]
    public void BuildPathFillsTheSlugsInOrder()
    {
        var route = Route.Get("/product/{product}/price/{int:price}", Callback);

        Assert.Equal("/product/1/price/2", route.BuildPath(1, 2));
        Assert.Equal("/product/1.5/price/", route.BuildPath(1.5));
    }

    [Fact]
    public void ExtrasAndMiddlewaresAreKept()
    {
        var route = Route.Get("/reports", Callback, [typeof(TraceMiddleware)], new Dictionary<string, object?> { ["scope"] = "billing" });

        Assert.Equal([typeof(TraceMiddleware)], route.Middlewares);
        Assert.Equal("billing", route.Extras["scope"]);
    }

    [Fact]
    public void AMiddlewareMustImplementTheContract()
    {
        var exception = Assert.Throws<ArgumentException>(() => Route.Get("/", Callback, [typeof(string)]));

        Assert.Contains("[System.String] is not a middleware", exception.Message);
    }
}
