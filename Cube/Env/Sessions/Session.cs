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
    // A cookie that cannot be an id of NewId() never reaches the store: neither a forged
    // multi-kilobyte value nor odd characters get sent to Redis or the database
    readonly string? requestedId = IsWellFormedId(requestedId) ? requestedId : null;
    readonly Dictionary<string, Dictionary<string, object?>> namespaces = [];
    readonly List<string> regeneratedIds = [];
    string? id;
    bool isLoaded;
    bool isUsed;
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

    // The previous id is destroyed with the next save, or by DestroyRegeneratedIds() when the request fails: a session does its I/O only when it loads and saves
    public void RegenerateId()
    {
        Load();
        if (isStored)
            regeneratedIds.Add(id!);

        id = NewId();
        isStored = false;
        needsCookie = true;
    }

    /// <summary>Reads the stored session ahead, so that using it during the request does no I/O.</summary>
    public async Task LoadAsync()
    {
        if (isLoaded)
            return;

        Apply(requestedId is null ? null : await Configuration.Store.ReadAsync(requestedId));
    }

    public Response SaveInto(Response response) => SyncPath.Result(SaveCore(false, response));

    public Task<Response> SaveIntoAsync(Response response) => SaveCore(true, response).AsTask();

    public void DestroyRegeneratedIds() => SyncPath.Wait(DestroyRegeneratedIdsCore(false));

    public Task DestroyRegeneratedIdsAsync() => DestroyRegeneratedIdsCore(true).AsTask();

    async ValueTask<Response> SaveCore(bool async, Response response)
    {
        await DestroyRegeneratedIdsCore(async);
        if (!isUsed)
            return response;

        var store = Configuration.Store;
        var payload = JsonSerializer.Serialize(namespaces);
        if (isStored)
        {
            if (async)
                await store.UpdateAsync(id!, payload);
            else
                store.Update(id!, payload);

            return response;
        }

        var isEmpty = namespaces.Values.All(values => values.Count == 0);
        if (isEmpty && !needsCookie)
            return response;

        if (async)
            await store.CreateAsync(id!, payload);
        else
            store.Create(id!, payload);
        isStored = true;

        return response.WithCookie(Configuration.CookieName, id!, new CookieOptions
        {
            HttpOnly = true,
            Path = "/",
            SameSite = Configuration.SameSite,
            Secure = Configuration.SecureCookie ?? (isSecureRequest || EnvironmentHelpers.IsProduction()),
        });
    }

    async ValueTask DestroyRegeneratedIdsCore(bool async)
    {
        foreach (var regenerated in regeneratedIds)
        {
            if (async)
                await Configuration.Store.DestroyAsync(regenerated);
            else
                Configuration.Store.Destroy(regenerated);
        }

        regeneratedIds.Clear();
    }

    void Load()
    {
        isUsed = true;
        if (!isLoaded)
            Apply(requestedId is null ? null : Configuration.Store.Read(requestedId));
    }

    // An unknown id is never adopted: a session id planted by someone else cannot be used to fixate a session
    void Apply(string? storedPayload)
    {
        isLoaded = true;
        if (storedPayload is not null)
        {
            id = requestedId;
            isStored = true;
            foreach (var (name, values) in Decode(storedPayload))
                namespaces[name] = values;
            return;
        }

        id = NewId();
    }

    static IEnumerable<(string, Dictionary<string, object?>)> Decode(string payload) =>
        JsonHelpers.Parse(payload) is Dictionary<string, object?> decoded
            ? decoded.Select(entry => (entry.Key, entry.Value as Dictionary<string, object?> ?? []))
            : [];

    const int IdBytes = 32;

    static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(IdBytes));

    static bool IsWellFormedId(string? id) =>
        id is { Length: IdBytes * 2 } && id.All(char.IsAsciiHexDigitLower);
}
