using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Web.Helpers;

public class StaticServer : WebApi
{
    public StaticServer(string directory, bool secure = true, bool supportsIndex = true)
    {
        Directory = Path.GetFullPath(directory);
        if (!System.IO.Directory.Exists(Directory))
            throw new DirectoryNotFoundException($"StaticServer cannot serve [{Directory}]: the directory does not exist");

        IsSecure = secure;
        var indexFile = Path.Combine(Directory, "index.html");
        IndexFile = supportsIndex && File.Exists(indexFile) ? indexFile : null;
    }

    public string Directory { get; }

    public bool IsSecure { get; }

    public string? IndexFile { get; }

    public void RegisterFallbackRoute(Router router)
    {
        if (IndexFile is null)
            return;

        router.AddRoutes(Route.File("/{any:any}", IndexFile));
    }

    public override Task<Response?> Handle(Request request) => Task.FromResult(Serve(request));

    Response? Serve(Request request)
    {
        if (request.Method is not ("GET" or "HEAD"))
            return null;

        var path = Uri.UnescapeDataString(request.Path);
        var target = Path.GetFullPath(Path.Join(Directory, path));

        if (IsPathDangerous(target) || (IsSecure && IsPathPrivate(path)))
            return null;
        if (File.Exists(target))
            return Response.File(target);
        if (IndexFile is not null && path == "/")
            return Response.File(IndexFile);

        return null;
    }

    protected virtual bool IsPathPrivate(string path) =>
        path.Split('/').Any(segment => segment.StartsWith('.') && segment != ".well-known");

    protected virtual bool IsPathDangerous(string target)
    {
        var resolved = File.Exists(target) ? File.ResolveLinkTarget(target, true)?.FullName ?? target : target;
        return resolved != Directory && !resolved.StartsWith(Directory + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
