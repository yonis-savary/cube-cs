using System.Text.RegularExpressions;
using Cube.Web;
using Cube.Web.Http;

namespace Cube.Security;

public sealed partial class BearerAuthentication(Authentication authentication) : IRouteMiddleware
{
    public async Task<Response> Handle(Request request, Func<Request, Task<Response>> next)
    {
        if (TokenOf(request) is not { } token)
            return await next(request);
        if (token != "" && await authentication.AttemptBearerTokenAsync(token))
            return await next(request);

        // RFC 6750 §3: a refused token is answered with the scheme and the invalid_token error code
        return Response.Unauthorized("Invalid bearer token")
            .WithHeaders(new Dictionary<string, string> { ["WWW-Authenticate"] = "Bearer error=\"invalid_token\"" });
    }

    public static string? TokenOf(Request request) =>
        BearerScheme().Match((request.GetHeader("Authorization") ?? "").Trim()) is { Success: true } match
            ? match.Groups[1].Value.Trim()
            : null;

    // RFC 7235 §2.1: the scheme name is case-insensitive
    [GeneratedRegex("^Bearer(?: +(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex BearerScheme();
}
