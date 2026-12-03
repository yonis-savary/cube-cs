using Cube.Core;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Env.Sessions;

// Counts the calls a session makes, to show which path each one took
public sealed class SpyStore : ISessionStore
{
    readonly MemorySessionStore inner = new();

    public List<string> Calls { get; } = [];

    public string? Read(string id) => Record("Read", inner.Read(id));

    public void Create(string id, string payload) => Record("Create", () => inner.Create(id, payload));

    public bool Update(string id, string payload) => Record("Update", inner.Update(id, payload));

    public void Destroy(string id) => Record("Destroy", () => inner.Destroy(id));

    public Task<string?> ReadAsync(string id) => Task.FromResult(Record("ReadAsync", inner.Read(id)));

    public Task CreateAsync(string id, string payload) => Task.FromResult(Record("CreateAsync", () => inner.Create(id, payload)));

    public Task<bool> UpdateAsync(string id, string payload) => Task.FromResult(Record("UpdateAsync", inner.Update(id, payload)));

    public Task DestroyAsync(string id) => Task.FromResult(Record("DestroyAsync", () => inner.Destroy(id)));

    T Record<T>(string call, T result)
    {
        Calls.Add(call);
        return result;
    }

    bool Record(string call, Action action)
    {
        action();
        Calls.Add(call);
        return true;
    }
}

public class SessionAsyncTests
{
    static Request RequestWithCookie(string? id) =>
        new("GET", "/", cookies: id is null ? null : new Dictionary<string, string> { ["cube_session"] = id });

    static string StoredSession(SpyStore store)
    {
        var session = Session.FromRequest(RequestWithCookie(null), new SessionConfiguration(store: store));
        session.Set("cart", 3);
        var id = session.SaveInto(Response.Ok()).Cookies.Single().Value;
        store.Calls.Clear();
        return id;
    }

    [Fact]
    public async Task ALoadedSessionIsUsedAndSavedWithoutSynchronousCalls()
    {
        var store = new SpyStore();
        var session = Session.FromRequest(RequestWithCookie(StoredSession(store)), new SessionConfiguration(store: store));

        await session.LoadAsync();
        session.Set("cart", session.Get<long>("cart") + 1);
        await session.SaveIntoAsync(Response.Ok());

        Assert.Equal(["ReadAsync", "UpdateAsync"], store.Calls);
    }

    [Fact]
    public async Task ALoadedSessionNobodyUsedIsNotWrittenBack()
    {
        var store = new SpyStore();
        var session = Session.FromRequest(RequestWithCookie(StoredSession(store)), new SessionConfiguration(store: store));

        await session.LoadAsync();
        var response = await session.SaveIntoAsync(Response.Ok());

        Assert.Equal(["ReadAsync"], store.Calls);
        Assert.Empty(response.Cookies);
    }

    [Fact]
    public async Task ARegeneratedIdIsDestroyedWhenTheSessionIsSaved()
    {
        var store = new SpyStore();
        var previous = StoredSession(store);
        var session = Session.FromRequest(RequestWithCookie(previous), new SessionConfiguration(store: store));
        await session.LoadAsync();

        session.RegenerateId();
        Assert.Equal(["ReadAsync"], store.Calls);

        var response = await session.SaveIntoAsync(Response.Ok());
        Assert.Equal(["ReadAsync", "DestroyAsync", "CreateAsync"], store.Calls);
        Assert.Null(store.Read(previous));
        Assert.NotEqual(previous, response.Cookies.Single().Value);
    }

    [Fact]
    public async Task AFailedRequestStillDestroysTheSessionItRegenerated()
    {
        var store = new SpyStore();
        var previous = StoredSession(store);
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/logout", object () =>
        {
            Session.Instance.RegenerateId();
            throw new InvalidOperationException("The audit log is down");
        }));

        var request = new Request("GET", "/logout", cookies: new Dictionary<string, string> { ["cube_session"] = previous });

        var response = await Cube.Env.Configuration.Configuration.WithInstanceAsync(new Cube.Env.Configuration.Configuration(new SessionConfiguration(store: store)), () =>
            Scope.RunAsync(() => Server.Respond(request, router)));

        Assert.Equal(StatusCode.InternalServerError, response.Status);
        Assert.Null(store.Read(previous));
    }
}
