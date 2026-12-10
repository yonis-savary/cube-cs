using Cube.Web.Helpers;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Web.Helpers;

public sealed class StaticServerTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("cube-static-").FullName;

    public StaticServerTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "public", "css"));
        Directory.CreateDirectory(Path.Combine(root, "public", ".well-known"));
        File.WriteAllText(Path.Combine(root, "public", "index.html"), "<h1>Shop</h1>");
        File.WriteAllText(Path.Combine(root, "public", "css", "app.css"), "body {}");
        File.WriteAllText(Path.Combine(root, "public", ".env"), "SECRET=1");
        File.WriteAllText(Path.Combine(root, "public", ".well-known", "security.txt"), "Contact: security@shop.test");
        File.WriteAllText(Path.Combine(root, "secret.txt"), "outside");
    }

    public void Dispose() => Directory.Delete(root, true);

    async Task<Response> Route(string path, bool secure = true, bool supportsIndex = true, string method = "GET", IReadOnlyDictionary<string, string>? headers = null)
    {
        var router = new Router(new RouterConfiguration(loadControllers: false, apis: [new StaticServer(Path.Combine(root, "public"), secure, supportsIndex)]));
        return await router.Route(new Request(method, path, headers: headers));
    }

    [Fact]
    public async Task AServedFileAnswersARange()
    {
        var response = await Route("/css/app.css", headers: new Dictionary<string, string> { ["Range"] = "bytes=-2" });

        Assert.Equal((StatusCode.PartialContent, new ByteRange(5, 2), "bytes 5-6/7"), (response.Status, response.FileRange, response.GetHeader("Content-Range")));
    }

    [Theory]
    [InlineData("GET", 200)]
    [InlineData("HEAD", 200)]
    [InlineData("POST", 404)]
    [InlineData("DELETE", 404)]
    [InlineData("PUT", 404)]
    public async Task ServesOnGetAndHeadOnly(string method, int status) =>
        Assert.Equal(status, (await Route("/css/app.css", method: method)).Status);

    [Theory]
    [InlineData("/css/app.css", 200, "css/app.css")]
    [InlineData("/", 200, "index.html")]
    [InlineData("/.well-known/security.txt", 200, ".well-known/security.txt")]
    [InlineData("/.env", 404, null)]
    [InlineData("/../secret.txt", 404, null)]
    [InlineData("/%2e%2e/secret.txt", 404, null)]
    [InlineData("/css/missing.css", 404, null)]
    public async Task ServesTheFilesOfItsDirectoryOnly(string path, int status, string? file)
    {
        var response = await Route(path);

        Assert.Equal(status, response.Status);
        Assert.Equal(file is null ? null : Path.Combine(root, "public", file), response.FilePath);
    }

    [Fact]
    public async Task AnUnsecuredServerServesDotFiles() =>
        Assert.Equal(StatusCode.Ok, (await Route("/.env", secure: false)).Status);

    [Theory]
    [InlineData("/../secret.txt")]
    [InlineData("/%2e%2e/secret.txt")]
    [InlineData("/..%2Fsecret.txt")]
    public async Task AnUnsecuredServerStillRefusesPathsLeavingItsDirectory(string path) =>
        Assert.Equal(StatusCode.NotFound, (await Route(path, secure: false)).Status);

    [Fact]
    public async Task WithoutIndexTheRootIsNotServed() =>
        Assert.Equal(StatusCode.NotFound, (await Route("/", supportsIndex: false)).Status);

    [Fact]
    public async Task TheFallbackRouteServesTheIndexFile()
    {
        var server = new StaticServer(Path.Combine(root, "public"));
        var router = new Router(new RouterConfiguration(loadControllers: false, apis: [server]));
        server.RegisterFallbackRoute(router);

        var response = await router.Route(new Request("GET", "/products/42"));

        Assert.Equal(Path.Combine(root, "public", "index.html"), response.FilePath);
    }

    [Fact]
    public void AMissingDirectoryIsRefused() =>
        Assert.Throws<DirectoryNotFoundException>(() => new StaticServer(Path.Combine(root, "nowhere")));
}
