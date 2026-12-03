using System.Security.Cryptography;
using System.Text;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Web.Helpers;

public abstract class AuthenticationMiddleware<TSelf> : IRouteMiddleware where TSelf : AuthenticationMiddleware<TSelf>
{
    public static string Identifier => typeof(TSelf).FullName!;

    public abstract IEnumerable<string> GetUserPermissions();

    public abstract Response GetErrorResponse(IReadOnlyList<string> missingPermissions);

    public Task<Response> Handle(Request request, Func<Request, Task<Response>> next)
    {
        var neededPermissions = (request.Route?.Extras ?? new Dictionary<string, object?>())
            .Where(extra => extra.Key.StartsWith($"{Identifier}-", StringComparison.Ordinal))
            .SelectMany(extra => (IEnumerable<string>)extra.Value!);

        var missing = MissingPermissions(neededPermissions);
        return missing.Count == 0
            ? next(request)
            : Task.FromResult(GetErrorResponse(missing));
    }

    public IReadOnlyList<string> MissingPermissions(IEnumerable<string> neededPermissions) =>
        [.. neededPermissions.Except(GetUserPermissions())];

    public static void Guard(IReadOnlyList<string> neededPermissions, Action<Router> routes, Router? router = null)
    {
        router ??= Router.Instance;

        // One key per permission list, so a nested guard adds to the outer one instead of replacing it
        var listHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', neededPermissions))));
        router.Group("/", [typeof(TSelf)], new Dictionary<string, object?> { [$"{Identifier}-{listHash}"] = neededPermissions }, function: routes);
    }
}
