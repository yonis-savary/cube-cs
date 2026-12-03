using Cube.Web;
using Cube.Web.Http;

namespace Cube.Security;

public sealed class CrossOriginProtection(CrossOriginProtectionConfiguration configuration) : IRouteMiddleware
{
    static readonly HashSet<string> SafeMethods = ["GET", "HEAD", "OPTIONS"];

    public Task<Response> Handle(Request request, Func<Request, Task<Response>> next) =>
        IsAllowed(request)
            ? next(request)
            : Task.FromResult(Response.Forbidden("Cross-origin request refused"));

    public bool IsAllowed(Request request)
    {
        if (SafeMethods.Contains(request.Method))
            return true;

        var fetchSite = request.GetHeader("Sec-Fetch-Site");
        if (fetchSite is "same-origin" or "none")
            return true;

        var origin = request.GetHeader("Origin");
        if (origin is not null && configuration.TrustedOrigins.Contains(origin))
            return true;
        if (fetchSite is not null)
            return false;

        // Clients other than browsers send no Origin: SameSite cookies already keep their requests from carrying a session
        if (origin is null)
            return true;

        return Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
            && string.Equals(originUri.Authority, request.GetHeader("Host"), StringComparison.OrdinalIgnoreCase);
    }
}
