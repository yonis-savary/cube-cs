using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Cube.Core;
using Cube.Data.Models;
using Cube.Env.Caches;
using Cube.Events;
using Cube.Security.Events;
using Cube.Web;
using Cube.Web.Http;
using Microsoft.AspNetCore.Http;

namespace Cube.Security;

public sealed partial class RememberMe(
    RememberMeConfiguration? configuration = null,
    Cache? cache = null,
    Authentication? authentication = null,
    EventDispatcher? events = null) : Component<RememberMe>, IRouteMiddleware
{
    public RememberMeConfiguration Configuration { get; } = configuration ?? RememberMeConfiguration.Resolve();

    Authentication Authentication => authentication ?? Authentication.Instance;

    Cache Tokens => (cache ?? Cache.Instance).Child("remember-me-tokens");

    Cache UserGenerations => (cache ?? Cache.Instance).Child("remember-me-users");

    public async Task<Response> Handle(Request request, Func<Request, Task<Response>> next)
    {
        if (Authentication.IsLogged() || TokenOf(request) is not { } token || RememberedUserOf(token) is not { } userId)
            return await next(request);

        if (!Authentication.LoginById(userId))
        {
            DropToken(token);
            return await next(request);
        }

        var user = Authentication.User();
        new RememberedUser(user, userId).Dispatch(events ?? EventDispatcher.Instance);
        if (!Configuration.RefreshTokenOnRemember)
            return await next(request);

        DropToken(token);
        var refreshedToken = Issue(userId);
        var response = await next(request);

        var handlerSetTheCookie = response.Cookies.Any(cookie => cookie.Name == Configuration.CookieName);
        return handlerSetTheCookie ? response : WithTokenCookie(response, refreshedToken);
    }

    public Response Register(Model user, Response response)
    {
        var userId = user.GetId() ?? throw new ArgumentException($"Cannot remember a [{user.GetType().Name}] without a primary key value: save it first", nameof(user));
        return WithTokenCookie(response, Issue(userId));
    }

    public Response Forget(Request request, Response response)
    {
        if (TokenOf(request) is { } token)
            DropToken(token);

        // Without this the browser keeps sending a token nothing answers to
        return response.WithCookie(Configuration.CookieName, "", CookieOptions(DateTimeOffset.UnixEpoch));
    }

    // Every token carries the generation of its user when issued: a new one invalidates them all, with no token list to keep in sync
    public void ForgetUser(object user)
    {
        var userId = user is Model model ? model.GetId()! : user;
        UserGenerations.Set(KeyOfUser(userId), NewGeneration(), Configuration.CookieDuration);
    }

    string Issue(object userId)
    {
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        var generation = UserGenerations.Get<string>(KeyOfUser(userId)) ?? NewGeneration();

        UserGenerations.Set(KeyOfUser(userId), generation, Configuration.CookieDuration);
        Tokens.Set(KeyOfToken(token), new Dictionary<string, object> { ["user"] = userId, ["generation"] = generation }, Configuration.CookieDuration);
        return token;
    }

    object? RememberedUserOf(string token)
    {
        if (Tokens.Get(KeyOfToken(token)) is not IReadOnlyDictionary<string, object?> entry || entry.GetValueOrDefault("user") is not { } userId)
            return null;

        var isCurrentGeneration = UserGenerations.Get<string>(KeyOfUser(userId)) is { } generation && generation == entry.GetValueOrDefault("generation") as string;
        return isCurrentGeneration ? userId : null;
    }

    string? TokenOf(Request request) =>
        request.Cookies.GetValueOrDefault(Configuration.CookieName) is { } token && TokenFormat().IsMatch(token) ? token : null;

    void DropToken(string token) => Tokens.Delete(KeyOfToken(token));

    Response WithTokenCookie(Response response, string token) =>
        response.WithCookie(Configuration.CookieName, token, CookieOptions(DateTimeOffset.UtcNow + Configuration.CookieDuration));

    CookieOptions CookieOptions(DateTimeOffset expires) => new()
    {
        Expires = expires,
        Path = Configuration.CookiePath,
        Secure = Configuration.CookieSecure,
        HttpOnly = Configuration.CookieHttpOnly,
        SameSite = Configuration.CookieSameSite,
    };

    static string NewGeneration() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    static string KeyOfUser(object userId) => Convert.ToString(userId, CultureInfo.InvariantCulture)!;

    // Only a hash is stored: reading the cache must not hand out working cookies
    static string KeyOfToken(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex TokenFormat();
}
