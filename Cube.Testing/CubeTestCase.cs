using System.Text;
using System.Text.Json;
using Cube.Core;
using Cube.Data;
using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;
using Cube.Env;
using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;
using Cube.Env.Sessions.Stores;
using Cube.Queues.Drivers;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Http.Client;
using Cube.Web.Routing;
using Xunit;

namespace Cube.Testing;

/// <summary>
/// Calls the application's routes without an HTTP server. Each test gets its own scope, in which
/// <see cref="Database.Instance"/> is a fresh SQLite database where every migration ran, and
/// <see cref="Storage.Instance"/> a temporary directory, both dropped when the test ends.
/// </summary>
public abstract class CubeTestCase : IDisposable
{
    readonly IDisposable scope;
    readonly TemporaryFiles temporaryFiles;

    protected CubeTestCase()
    {
        scope = Scope.Begin();
        Storage = Scope.Current.Provide(new Storage(Path.Combine(Path.GetTempPath(), $"cube-test-{Guid.NewGuid():N}")));
        temporaryFiles = Scope.Current.Provide(new TemporaryFiles());
        Database = Scope.Current.Provide(MigratedDatabases.Create([.. Migrations()]));

        // The in-memory drivers live as long as the process: a test must not see the queues, cache entries or sessions of another
        Scope.Current.Provide(new MemoryQueueDriver());
        Scope.Current.Provide(new MemoryCacheDriver());
        Scope.Current.Provide(new MemorySessionStore());
        Scope.Current.Provide(Cache.GetDefaultInstance());
    }

    protected Database Database { get; }

    protected Storage Storage { get; }

    /// <summary>The cookies sent with every request: those the responses set are kept, so a session lasts across requests.</summary>
    protected Dictionary<string, string> Cookies { get; } = [];

    /// <summary>Called from the constructor: an override must not read the fields of the test class.</summary>
    protected virtual IEnumerable<Migration> Migrations() => Bunch.FromExtends<Migration>();

    protected virtual Router Router => Router.Instance;

    public Task<ResponseAssert> Get(string path, IReadOnlyDictionary<string, object?>? query = null, IReadOnlyDictionary<string, string>? headers = null) =>
        Send(Build("GET", path, query, headers: headers));

    public Task<ResponseAssert> Post(
        string path,
        IReadOnlyDictionary<string, object?>? post = null,
        IReadOnlyDictionary<string, object?>? query = null,
        IEnumerable<Upload>? uploads = null,
        IReadOnlyDictionary<string, string>? headers = null) =>
        Send(Build("POST", path, query, post, headers, uploads: uploads));

    public Task<ResponseAssert> Put(string path, IReadOnlyDictionary<string, object?>? post = null, IReadOnlyDictionary<string, object?>? query = null, IReadOnlyDictionary<string, string>? headers = null) =>
        Send(Build("PUT", path, query, post, headers));

    public Task<ResponseAssert> Patch(string path, IReadOnlyDictionary<string, object?>? post = null, IReadOnlyDictionary<string, object?>? query = null, IReadOnlyDictionary<string, string>? headers = null) =>
        Send(Build("PATCH", path, query, post, headers));

    public Task<ResponseAssert> Delete(string path, IReadOnlyDictionary<string, object?>? query = null, IReadOnlyDictionary<string, string>? headers = null) =>
        Send(Build("DELETE", path, query, headers: headers));

    public Task<ResponseAssert> GetJson(string path, object? body = null, IReadOnlyDictionary<string, string>? headers = null) => SendJson("GET", path, body, headers);

    public Task<ResponseAssert> PostJson(string path, object? body = null, IReadOnlyDictionary<string, string>? headers = null) => SendJson("POST", path, body, headers);

    public Task<ResponseAssert> PutJson(string path, object? body = null, IReadOnlyDictionary<string, string>? headers = null) => SendJson("PUT", path, body, headers);

    public Task<ResponseAssert> PatchJson(string path, object? body = null, IReadOnlyDictionary<string, string>? headers = null) => SendJson("PATCH", path, body, headers);

    public Task<ResponseAssert> DeleteJson(string path, object? body = null, IReadOnlyDictionary<string, string>? headers = null) => SendJson("DELETE", path, body, headers);

    /// <summary>Answers the request as the web server would, session and error handling included.</summary>
    public async Task<ResponseAssert> Send(Request request)
    {
        var response = await Scope.RunAsync(() => Server.Respond(request, Router));
        KeepCookiesOf(response);
        return new ResponseAssert(response);
    }

    public Upload MakeUpload(string inputName, byte[] content, string? filename = null, string type = "text/plain")
    {
        var tempName = temporaryFiles.Create("cube-upload-");
        File.WriteAllBytes(tempName, content);
        return new Upload(inputName, filename ?? Path.GetFileName(tempName), type, tempName, content.LongLength);
    }

    public Upload MakeUpload(string inputName, string content, string? filename = null, string type = "text/plain") =>
        MakeUpload(inputName, Encoding.UTF8.GetBytes(content), filename, type);

    public Upload MakeUpload(string inputName, long size, string? filename = null, string type = "text/plain") =>
        MakeUpload(inputName, new byte[size], filename, type);

    public HttpMocks MockHttp<TFetcher>(params IEnumerable<Route> routes) where TFetcher : HttpFetcher => HttpMocks.Instance.Mock<TFetcher>(routes);

    public void AssertModelExists<TModel>(IReadOnlyDictionary<string, object?> conditions) where TModel : Model<TModel>, IModelDescriptor, new() =>
        Assert.True(Model<TModel>.ExistsWhere(conditions, Database), $"No {typeof(TModel).Name} matches {Describe(conditions)}");

    public void AssertModelMissing<TModel>(IReadOnlyDictionary<string, object?> conditions) where TModel : Model<TModel>, IModelDescriptor, new() =>
        Assert.False(Model<TModel>.ExistsWhere(conditions, Database), $"A {typeof(TModel).Name} matches {Describe(conditions)}");

    public virtual void Dispose()
    {
        temporaryFiles.Dispose();
        Database.Dispose();
        scope.Dispose();
        if (Directory.Exists(Storage.Root))
            Directory.Delete(Storage.Root, true);

        GC.SuppressFinalize(this);
    }

    Task<ResponseAssert> SendJson(string method, string path, object? body, IReadOnlyDictionary<string, string>? headers)
    {
        var withType = new Dictionary<string, string>(headers ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Type"] = "application/json",
        };

        return Send(Build(method, path, headers: withType, body: JsonSerializer.Serialize(body, Response.JsonOptions)));
    }

    Request Build(
        string method,
        string path,
        IReadOnlyDictionary<string, object?>? query = null,
        IReadOnlyDictionary<string, object?>? post = null,
        IReadOnlyDictionary<string, string>? headers = null,
        string body = "",
        IEnumerable<Upload>? uploads = null) =>
        new(method, path, query, post, headers, body, "127.0.0.1", new Dictionary<string, string>(Cookies), uploads);

    void KeepCookiesOf(Response response)
    {
        foreach (var cookie in response.Cookies)
        {
            var expired = cookie.Options.MaxAge <= TimeSpan.Zero || cookie.Options.Expires <= DateTimeOffset.UtcNow;
            if (expired)
                Cookies.Remove(cookie.Name);
            else
                Cookies[cookie.Name] = cookie.Value;
        }
    }

    static string Describe(IReadOnlyDictionary<string, object?> conditions) =>
        string.Join(", ", conditions.Select(condition => $"{condition.Key} = {condition.Value ?? "null"}"));
}
