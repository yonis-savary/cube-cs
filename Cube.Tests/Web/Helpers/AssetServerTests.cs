using Cube.Web.Helpers;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Web.Helpers;

public sealed class AssetServerTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("cube-assets-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public async Task FindsAnAssetByTheEndOfItsPath()
    {
        Directory.CreateDirectory(Path.Combine(root, "Assets", "css"));
        File.WriteAllText(Path.Combine(root, "Assets", "css", "shop.css"), "body {}");
        var router = new Router(new RouterConfiguration(loadControllers: false, apis: [new AssetServer(directories: [Path.Combine(root, "Assets")])]));

        var found = await router.Route(new Request("GET", "/assets/shop.css"));
        var missing = await router.Route(new Request("GET", "/assets/admin.css"));

        Assert.Equal(Path.Combine(root, "Assets", "css", "shop.css"), found.FilePath);
        Assert.Equal((StatusCode.NotFound, "[admin.css] file not found"), (missing.Status, missing.Body));
    }
}
