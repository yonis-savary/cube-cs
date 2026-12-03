using System.Security.Cryptography;
using System.Text.Json;
using Cube.Core;
using Cube.Helpers;
using Cube.Web.Http;
using Microsoft.AspNetCore.Http;

namespace Cube.Env.Sessions;

public sealed class Session(SessionConfiguration? configuration = null, string? requestedId = null, bool isSecureRequest = false)
    : Component<Session>, IHasDefaultInstance<Session>
{
    readonly Dictionary<string, Dictionary<string, object?>> namespaces = [];
    string? id;
    bool isLoaded;
    bool isStored;
    bool needsCookie;

    public SessionConfiguration Configuration { get; } = configuration ?? SessionConfiguration.Resolve();

    public string Id
    {
        get
        {
            Load();
            return id!;
        }
    }

    public static Session GetDefaultInstance() => new();

    public static Session FromRequest(Request request, SessionConfiguration? configuration = null)
    {
        configuration ??= SessionConfiguration.Resolve();
        return new Session(configuration, request.Cookies.GetValueOrDefault(configuration.CookieName), request.IsSecure);
    }

    public SessionNamespace Namespace(string name)
    {
        Load();
        if (!namespaces.TryGetValue(name, out var values))
            namespaces[name] = values = [];

        return new SessionNamespace(values);
    }

    public object? Get(string key, object? @default = null) => Namespace(Configuration.Namespace).Get(key, @default);

    public T? Get<T>(string key) => Namespace(Configuration.Namespace).Get<T>(key);

    public bool Has(string key) => Namespace(Configuration.Namespace).Has(key);

    public void Set(string key, object? value) => Namespace(Configuration.Namespace).Set(key, value);

    public void Unset(params IEnumerable<string> keys) => Namespace(Configuration.Namespace).Unset(keys);

    public void Clear() => Namespace(Configuration.Namespace).Clear();

    public void RegenerateId()
    {
        Load();
        if (isStored)
            Configuration.Store.Destroy(id!);

        id = NewId();
        isStored = false;
        needsCookie = true;
    }

    public Response SaveInto(Response response)
    {
        if (!isLoaded)
            return response;

        var payload = JsonSerializer.Serialize(namespaces);
        if (isStored)
        {
            Configuration.Store.Update(id!, payload);
            return response;
        }

        var isEmpty = namespaces.Values.All(values => values.Count == 0);
        if (isEmpty && !needsCookie)
            return response;

        Configuration.Store.Create(id!, payload);
        isStored = true;

        return response.WithCookie(Configuration.CookieName, id!, new CookieOptions
        {
            HttpOnly = true,
            Path = "/",
            SameSite = Configuration.SameSite,
            Secure = Configuration.SecureCookie ?? isSecureRequest,
        });
    }

    // An unknown id is never adopted: a session id planted by someone else cannot be used to fixate a session
    void Load()
    {
        if (isLoaded)
            return;
        isLoaded = true;

        if (requestedId is not null && Configuration.Store.Read(requestedId) is { } payload)
        {
            id = requestedId;
            isStored = true;
            foreach (var (name, values) in Decode(payload))
                namespaces[name] = values;
            return;
        }

        id = NewId();
    }

    static IEnumerable<(string, Dictionary<string, object?>)> Decode(string payload) =>
        JsonHelpers.Parse(payload) is Dictionary<string, object?> decoded
            ? decoded.Select(entry => (entry.Key, entry.Value as Dictionary<string, object?> ?? []))
            : [];

    static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
