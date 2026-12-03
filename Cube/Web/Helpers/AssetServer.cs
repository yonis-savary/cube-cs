using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Web.Helpers;

public class AssetServer(string route = "/assets/{file}", IEnumerable<string>? directories = null) : WebApi
{
    public const string DirectoriesExtra = "assets:directories";

    public string Route { get; } = route;

    public IReadOnlyList<string> Directories { get; } = [.. (directories ?? ["Assets"]).Select(Path.GetFullPath)];

    public override void Routes(Router router) =>
        router.AddRoutes(Cube.Web.Routing.Route.Get(Route, ServeAsset, extras: new Dictionary<string, object?> { [DirectoriesExtra] = Directories }));

    public static string? FindAssetFile(string target, IEnumerable<string> directories)
    {
        target = "/" + target.TrimStart('/');

        return directories
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            .FirstOrDefault(file => ("/" + file.Replace(Path.DirectorySeparatorChar, '/').TrimStart('/')).EndsWith(target, StringComparison.Ordinal));
    }

    static Response ServeAsset(Request request)
    {
        var target = request.SlugValues.Values.FirstOrDefault() ?? "";
        var directories = (IReadOnlyList<string>)request.Route!.Extras[DirectoriesExtra]!;

        if (target == "" || FindAssetFile(target, directories) is not { } file)
            return Response.Text($"[{target}] file not found", StatusCode.NotFound);

        return Response.File(file);
    }
}
