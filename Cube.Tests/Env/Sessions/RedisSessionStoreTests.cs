using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Tests.Data;
using Cube.Web.Http;

namespace Cube.Tests.Env.Sessions;

public sealed class RedisSessionStoreTests : IDisposable
{
    readonly RedisSessionStore store;

    public RedisSessionStoreTests()
    {
        if (!TestDatabases.ServicesEnabled)
            Assert.Skip("The redis service is off: run `make test` to start it");

        store = new RedisSessionStore("127.0.0.1", int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_REDIS_PORT") ?? "9913"), lifetime: TimeSpan.FromSeconds(1), prefix: $"test-session-{Guid.NewGuid():N}:");
    }

    public void Dispose() => store?.Dispose();

    [Fact]
    public async Task ReadsWritesAndDestroysASessionAsynchronously()
    {
        await store.CreateAsync("first", """{"cube":{"step":1}}""");

        Assert.True(await store.UpdateAsync("first", """{"cube":{"step":2}}"""));
        Assert.Equal("""{"cube":{"step":2}}""", await store.ReadAsync("first"));
        Assert.False(await store.UpdateAsync("unknown", "{}"));

        await store.DestroyAsync("first");
        Assert.Null(await store.ReadAsync("first"));
    }

    [Fact]
    public void ReadsWritesAndDestroysASession()
    {
        store.Create("first", """{"cube":{"step":1}}""");

        Assert.True(store.Update("first", """{"cube":{"step":2}}"""));
        Assert.Equal("""{"cube":{"step":2}}""", store.Read("first"));
        Assert.False(store.Update("unknown", "{}"));
        Assert.Null(store.Read("unknown"));

        store.Destroy("first");
        Assert.Null(store.Read("first"));
    }

    [Fact]
    public async Task ASessionExpiresAfterItsLifetime()
    {
        store.Create("short", "{}");

        await Task.Delay(1500, TestContext.Current.CancellationToken);

        Assert.Null(store.Read("short"));
        Assert.False(store.Update("short", "{}"));
    }

    [Fact]
    public void ASessionIsReadBackFromItsCookie()
    {
        var configuration = new SessionConfiguration(store: store);
        var first = new Session(configuration);
        first.Set("cart", "desk");
        var cookie = Assert.Single(first.SaveInto(Response.Ok()).Cookies);

        Assert.Equal("desk", new Session(configuration, cookie.Value).Get("cart"));
    }
}
