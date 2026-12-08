using Cube.Core;
using Cube.Data.Sql;
using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Events;
using Cube.Security;
using Cube.Security.Events;
using Cube.Security.Providers;
using Cube.Tests.Data;
using Cube.Web.Http;

namespace Cube.Tests.Security;

public sealed class InterleavingCacheDriver(ICacheDriver inner) : ICacheDriver
{
    public Action? BeforeNextSet { get; set; }

    public string? Get(string key) => inner.Get(key);

    public void Set(string key, string payload, TimeSpan timeToLive)
    {
        var interleaved = BeforeNextSet;
        BeforeNextSet = null;
        interleaved?.Invoke();
        inner.Set(key, payload, timeToLive);
    }

    public void Delete(string key) => inner.Delete(key);

    public long Increment(string key, long by, TimeSpan timeToLive) => inner.Increment(key, by, timeToLive);

    public IReadOnlyList<string> Clear(string keyPrefix) => inner.Clear(keyPrefix);
}

public sealed class RememberMeTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    const string CookieName = "remember-me-token";

    readonly InterleavingCacheDriver cacheDriver = new(new MemoryCacheDriver());
    readonly EventDispatcher events = new();

    Cache Cache => new(cacheDriver);

    Database Seed()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        Customer.CreateTable(database);
        new Customer { Email = "ada@shop.test", Login = "ada", Password = Customer.PhpHashOfCorrectHorse }.Save(database);
        return database;
    }

    Authentication NewAuthentication() =>
        new(new AuthenticationConfiguration(new ModelAuthentication(typeof(Customer))), new Session(new SessionConfiguration(store: new MemorySessionStore())), events);

    RememberMe RememberMeOf(Authentication authentication, bool refresh = true) =>
        new(new RememberMeConfiguration(refreshTokenOnRemember: refresh), Cache, authentication, events);

    string RegisterAda(Database database)
    {
        var authentication = NewAuthentication();
        Database.WithInstance(database, () => authentication.LoginById(1L));
        var response = RememberMeOf(authentication).Register(authentication.User(), Response.Ok());
        return Assert.Single(response.Cookies, cookie => cookie.Name == CookieName).Value;
    }

    async Task<(Authentication Authentication, Response Response)> Visit(Database database, string token, bool refresh = true)
    {
        var authentication = NewAuthentication();
        var request = new Request(cookies: new Dictionary<string, string> { [CookieName] = token });
        var response = await Database.WithInstanceAsync(database, () => RememberMeOf(authentication, refresh).Handle(request, _ => Task.FromResult(Response.Ok())));
        return (authentication, response);
    }

    [Fact]
    public async Task ARememberedUserIsLoggedBackInWithAFreshToken()
    {
        var database = Seed();
        var token = RegisterAda(database);
        var remembered = new List<object?>();
        events.On<RememberedUser>(user => remembered.Add(user.UserId));

        var (authentication, response) = await Visit(database, token);

        Assert.True(authentication.IsLogged());
        Assert.Equal(1L, authentication.UserId());
        Assert.Equal([1L], remembered);
        var refreshed = Assert.Single(response.Cookies, cookie => cookie.Name == CookieName);
        Assert.Matches("^[0-9a-f]{64}$", refreshed.Value);
        Assert.NotEqual(token, refreshed.Value);
        Assert.True(refreshed.Options.HttpOnly && refreshed.Options.Secure);

        Assert.False((await Visit(database, token)).Authentication.IsLogged());
        Assert.True((await Visit(database, refreshed.Value)).Authentication.IsLogged());
    }

    [Fact]
    public async Task WithoutRefreshTheSameTokenKeepsWorking()
    {
        var database = Seed();
        var token = RegisterAda(database);

        var (authentication, response) = await Visit(database, token, refresh: false);

        Assert.True(authentication.IsLogged());
        Assert.Empty(response.Cookies);
        Assert.True((await Visit(database, token, refresh: false)).Authentication.IsLogged());
    }

    [Theory]
    [InlineData("not-a-token")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task AnUnknownTokenLogsNobodyIn(string token)
    {
        var database = Seed();
        RegisterAda(database);

        var (authentication, response) = await Visit(database, token);

        Assert.False(authentication.IsLogged());
        Assert.Empty(response.Cookies);
    }

    [Fact]
    public async Task ForgettingAUserInvalidatesAllItsTokens()
    {
        var database = Seed();
        var first = RegisterAda(database);
        var second = RegisterAda(database);

        RememberMeOf(NewAuthentication()).ForgetUser(1L);

        Assert.False((await Visit(database, first)).Authentication.IsLogged());
        Assert.False((await Visit(database, second)).Authentication.IsLogged());
        Assert.True((await Visit(database, RegisterAda(database))).Authentication.IsLogged());
    }

    [Fact]
    public async Task IssuingATokenCannotUndoAConcurrentForget()
    {
        var database = Seed();
        var stolen = RegisterAda(database);
        cacheDriver.BeforeNextSet = () => RememberMeOf(NewAuthentication()).ForgetUser(1L);

        RegisterAda(database);

        Assert.False((await Visit(database, stolen, refresh: false)).Authentication.IsLogged());
    }

    [Fact]
    public async Task TheAsyncApiRegistersAndForgets()
    {
        var database = Seed();
        var authentication = NewAuthentication();
        Database.WithInstance(database, () => authentication.LoginById(1L));
        var rememberMe = RememberMeOf(authentication);

        var token = Assert.Single((await rememberMe.RegisterAsync(authentication.User(), Response.Ok())).Cookies).Value;
        Assert.True((await Visit(database, token, refresh: false)).Authentication.IsLogged());

        var request = new Request(cookies: new Dictionary<string, string> { [CookieName] = token });
        Assert.Equal("", Assert.Single((await rememberMe.ForgetAsync(request, Response.Ok())).Cookies).Value);
        Assert.False((await Visit(database, token)).Authentication.IsLogged());

        var other = Assert.Single((await rememberMe.RegisterAsync(authentication.User(), Response.Ok())).Cookies).Value;
        await rememberMe.ForgetUserAsync(1L);
        Assert.False((await Visit(database, other)).Authentication.IsLogged());
    }

    [Fact]
    public async Task ForgettingARequestDropsItsTokenAndExpiresTheCookie()
    {
        var database = Seed();
        var token = RegisterAda(database);
        var request = new Request(cookies: new Dictionary<string, string> { [CookieName] = token });

        var response = RememberMeOf(NewAuthentication()).Forget(request, Response.Ok());

        var expired = Assert.Single(response.Cookies);
        Assert.Equal("", expired.Value);
        Assert.True(expired.Options.Expires < DateTimeOffset.UtcNow);
        Assert.False((await Visit(database, token)).Authentication.IsLogged());
    }

    [Fact]
    public async Task LoggingOutBehindTheMiddlewareForgetsTheToken()
    {
        var database = Seed();
        var token = RegisterAda(database);
        var authentication = NewAuthentication();
        var request = new Request(cookies: new Dictionary<string, string> { [CookieName] = token });

        var response = await Database.WithInstanceAsync(database, () => RememberMeOf(authentication, refresh: false).Handle(request, _ =>
        {
            authentication.Logout();
            return Task.FromResult(Response.Ok());
        }));

        Assert.Equal("", Assert.Single(response.Cookies).Value);
        Assert.False((await Visit(database, token)).Authentication.IsLogged());
    }

    [Fact]
    public async Task LoggingOutAnywhereDropsTheTokenOfTheRequest()
    {
        var database = Seed();
        var token = RegisterAda(database);
        var authentication = NewAuthentication();
        new RememberMeLogoutListener().Register(events);

        Scope.Run(() =>
        {
            Scope.Current.Provide(new Request(cookies: new Dictionary<string, string> { [CookieName] = token }));
            Scope.Current.Provide(RememberMeOf(authentication));
            Database.WithInstance(database, () => authentication.LoginById(1L));
            authentication.Logout();
        });

        Assert.False((await Visit(database, token)).Authentication.IsLogged());
    }

    [Fact]
    public async Task ALoggedUserIsLeftAlone()
    {
        var database = Seed();
        var token = RegisterAda(database);
        var authentication = NewAuthentication();
        Database.WithInstance(database, () => authentication.LoginById(1L));
        var request = new Request(cookies: new Dictionary<string, string> { [CookieName] = token });

        var response = await RememberMeOf(authentication).Handle(request, _ => Task.FromResult(Response.Ok()));

        Assert.Empty(response.Cookies);
        Assert.True((await Visit(database, token)).Authentication.IsLogged());
    }
}
