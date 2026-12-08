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
        var loggedBeforeHandler = false;
        var response = await RememberOrPass(request, passed =>
        {
            loggedBeforeHandler = Authentication.IsLogged();
            return next(passed);
        });

        var loggedOut = loggedBeforeHandler && !Authentication.IsLogged() && TokenOf(request) is not null;
        return loggedOut ? await ForgetAsync(request, response) : response;
    }

    async Task<Response> RememberOrPass(Request request, Func<Request, Task<Response>> next)
    {
        if (Authentication.IsLogged() || TokenOf(request) is not { } token || await RememberedUserOf(true, token) is not { } userId)
            return await next(request);

        if (!await Authentication.LoginByIdAsync(userId))
        {
            await DropToken(true, token);
            return await next(request);
        }

        var user = Authentication.User();
        new RememberedUser(user, userId).Dispatch(events ?? EventDispatcher.Instance);
        if (!Configuration.RefreshTokenOnRemember)
            return await next(request);

        await DropToken(true, token);
        var refreshedToken = await Issue(true, userId);
        var response = await next(request);

        var handlerSetTheCookie = response.Cookies.Any(cookie => cookie.Name == Configuration.CookieName);
        return handlerSetTheCookie ? response : WithTokenCookie(response, refreshedToken);
    }

    public Response Register(Model user, Response response) => SyncPath.Result(RegisterCore(false, user, response));

    public Task<Response> RegisterAsync(Model user, Response response) => RegisterCore(true, user, response).AsTask();

    public Response Forget(Request request, Response response) => SyncPath.Result(ForgetCore(false, request, response));

    public Task<Response> ForgetAsync(Request request, Response response) => ForgetCore(true, request, response).AsTask();

    // Every token carries the generation of its user when issued: a new one invalidates them all, with no token list to keep in sync
    public void ForgetUser(object user) => SyncPath.Wait(ForgetUserCore(false, user));

    public Task ForgetUserAsync(object user) => ForgetUserCore(true, user).AsTask();

    internal void ForgetTokenOf(Request request)
    {
        if (TokenOf(request) is { } token)
            SyncPath.Wait(DropToken(false, token));
    }

    async ValueTask<Response> RegisterCore(bool async, Model user, Response response)
    {
        var userId = user.GetId() ?? throw new ArgumentException($"Cannot remember a [{user.GetType().Name}] without a primary key value: save it first", nameof(user));
        return WithTokenCookie(response, await Issue(async, userId));
    }

    async ValueTask<Response> ForgetCore(bool async, Request request, Response response)
    {
        if (TokenOf(request) is { } token)
            await DropToken(async, token);

        // Without this the browser keeps sending a token nothing answers to
        return response.WithCookie(Configuration.CookieName, "", CookieOptions(DateTimeOffset.UnixEpoch));
    }

    async ValueTask ForgetUserCore(bool async, object user)
    {
        var userId = user is Model model ? model.GetId()! : user;
        await Set(async, UserGenerations, KeyOfUser(userId), NewGeneration());
    }

    async ValueTask<string> Issue(bool async, object userId)
    {
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        var generation = await Get<string>(async, UserGenerations, KeyOfUser(userId)) ?? NewGeneration();

        await Set(async, UserGenerations, KeyOfUser(userId), generation);
        await Set(async, Tokens, KeyOfToken(token), new Dictionary<string, object> { ["user"] = userId, ["generation"] = generation });
        return token;
    }

    async ValueTask<object?> RememberedUserOf(bool async, string token)
    {
        var stored = async ? await Tokens.GetAsync(KeyOfToken(token)) : Tokens.Get(KeyOfToken(token));
        if (stored is not IReadOnlyDictionary<string, object?> entry || entry.GetValueOrDefault("user") is not { } userId)
            return null;

        var isCurrentGeneration = await Get<string>(async, UserGenerations, KeyOfUser(userId)) is { } generation && generation == entry.GetValueOrDefault("generation") as string;
        return isCurrentGeneration ? userId : null;
    }

    async ValueTask<T?> Get<T>(bool async, Cache cache, string key) => async ? await cache.GetAsync<T>(key) : cache.Get<T>(key);

    async ValueTask Set<T>(bool async, Cache cache, string key, T value)
    {
        if (async)
            await cache.SetAsync(key, value, Configuration.CookieDuration);
        else
            cache.Set(key, value, Configuration.CookieDuration);
    }

    string? TokenOf(Request request) =>
        request.Cookies.GetValueOrDefault(Configuration.CookieName) is { } token && TokenFormat().IsMatch(token) ? token : null;

    async ValueTask DropToken(bool async, string token)
    {
        if (async)
            await Tokens.DeleteAsync(KeyOfToken(token));
        else
            Tokens.Delete(KeyOfToken(token));
    }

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
