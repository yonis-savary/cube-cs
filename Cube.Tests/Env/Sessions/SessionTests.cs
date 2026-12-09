using Cube.Env;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Web.Http;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;

namespace Cube.Tests.Env.Sessions;

public class SessionTests
{
    static SessionConfiguration Configuration(ISessionStore? store = null, bool? secureCookie = null) =>
        new(store: store ?? new MemorySessionStore(), secureCookie: secureCookie);

    static Request RequestWithCookie(string? id, string scheme = "http") =>
        new("GET", "/", cookies: id is null ? null : new Dictionary<string, string> { ["cube_session"] = id }, scheme: scheme);

    [Fact]
    public void ASessionLastsAnHourByDefault()
    {
        Assert.Equal(TimeSpan.FromHours(1), new MemorySessionStore().Lifetime);
    }

    [Fact]
    public void AnUntouchedSessionStoresNothing()
    {
        var store = new MemorySessionStore();
        var session = Session.FromRequest(RequestWithCookie(null), Configuration(store));

        var response = session.SaveInto(Response.Ok());

        Assert.Empty(response.Cookies);
    }

    [Fact]
    public void ASessionThatStaysEmptyGetsNoCookie()
    {
        var session = Session.FromRequest(RequestWithCookie(null), Configuration());
        Assert.False(session.Has("cart"));

        Assert.Empty(session.SaveInto(Response.Ok()).Cookies);
    }

    [Fact]
    public void AWrittenSessionIsReadBackFromItsCookie()
    {
        var configuration = Configuration();
        var first = Session.FromRequest(RequestWithCookie(null), configuration);
        first.Set("cart", new Dictionary<string, object?> { ["desk"] = 2 });

        var cookie = Assert.Single(first.SaveInto(Response.Ok()).Cookies);
        var second = Session.FromRequest(RequestWithCookie(cookie.Value), configuration);

        Assert.Equal(("cube_session", first.Id), (cookie.Name, cookie.Value));
        Assert.True(cookie.Options.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, cookie.Options.SameSite);
        Assert.False(cookie.Options.Secure);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(2L, ((Dictionary<string, object?>)second.Get("cart")!)["desk"]);
    }

    [Fact]
    public void AKnownSessionIsSavedWithoutANewCookie()
    {
        var configuration = Configuration();
        var first = Session.FromRequest(RequestWithCookie(null), configuration);
        first.Set("step", 1);
        first.SaveInto(Response.Ok());

        var second = Session.FromRequest(RequestWithCookie(first.Id), configuration);
        second.Set("step", 2);

        Assert.Empty(second.SaveInto(Response.Ok()).Cookies);
        Assert.Equal(2L, Session.FromRequest(RequestWithCookie(first.Id), configuration).Get("step"));
    }

    [Fact]
    public void AnUnknownIdIsNeverAdopted()
    {
        var session = Session.FromRequest(RequestWithCookie("planted-by-someone-else"), Configuration());
        session.Set("step", 1);

        var cookie = Assert.Single(session.SaveInto(Response.Ok()).Cookies);

        Assert.NotEqual("planted-by-someone-else", cookie.Value);
        Assert.Equal(64, cookie.Value.Length);
    }

    [Fact]
    public void RegeneratingTheIdDropsTheOldSession()
    {
        var store = new MemorySessionStore();
        var configuration = Configuration(store);
        var first = Session.FromRequest(RequestWithCookie(null), configuration);
        first.Set("step", 1);
        first.SaveInto(Response.Ok());
        var oldId = first.Id;

        var second = Session.FromRequest(RequestWithCookie(oldId), configuration);
        second.RegenerateId();
        var cookie = Assert.Single(second.SaveInto(Response.Ok()).Cookies);

        Assert.Null(store.Read(oldId));
        Assert.NotEqual(oldId, cookie.Value);
        Assert.Equal(1L, Session.FromRequest(RequestWithCookie(cookie.Value), configuration).Get("step"));
    }

    [Fact]
    public void ASessionDestroyedDuringTheRequestIsNotRevived()
    {
        var store = new MemorySessionStore();
        var configuration = Configuration(store);
        var first = Session.FromRequest(RequestWithCookie(null), configuration);
        first.Set("step", 1);
        first.SaveInto(Response.Ok());

        var running = Session.FromRequest(RequestWithCookie(first.Id), configuration);
        running.Set("step", 2);
        store.Destroy(first.Id);

        Assert.Empty(running.SaveInto(Response.Ok()).Cookies);
        Assert.Null(store.Read(first.Id));
    }

    [Fact]
    public void NamespacesDoNotShareTheirKeys()
    {
        var session = new Session(Configuration());
        session.Set("name", "cube");
        session.Namespace("cart").Set("name", "desk");

        session.Namespace("cart").Unset("name");

        Assert.Equal("cube", session.Get("name"));
        Assert.False(session.Namespace("cart").Has("name"));
    }

    [Fact]
    public void AnExpiredSessionIsRefused()
    {
        var store = new MemorySessionStore(TimeSpan.FromSeconds(-1));
        store.Create("expired", "{}");

        Assert.Null(store.Read("expired"));
        Assert.False(store.Update("expired", "{}"));
    }

    [Theory]
    [InlineData("https", null, true)]
    [InlineData("http", null, false)]
    [InlineData("http", true, true)]
    [InlineData("https", false, false)]
    public void TheCookieIsSecureOverHttpsUnlessConfigured(string scheme, bool? secureCookie, bool secure)
    {
        var session = Session.FromRequest(RequestWithCookie(null, scheme), Configuration(secureCookie: secureCookie));
        session.Set("step", 1);

        Assert.Equal(secure, Assert.Single(session.SaveInto(Response.Ok()).Cookies).Options.Secure);
    }

    [Fact]
    public void AnHttpsRequestForwardedByATrustedProxyIsSecure()
    {
        var request = new Request("GET", "/", headers: new Dictionary<string, string> { ["X-Forwarded-Proto"] = "https" }, ip: "10.0.0.2");
        var behindProxy = new Cube.Env.Configuration.Configuration(new RouterConfiguration(trustedProxies: ["10.0.0.0/8"]));

        Assert.True(Cube.Env.Configuration.Configuration.WithInstance(behindProxy, () => request.IsSecure));
        Assert.False(request.IsSecure);
    }

    [Theory]
    [InlineData("production", true)]
    [InlineData("staging", false)]
    public void TheCookieIsSecureInProductionUnlessConfigured(string environmentName, bool secure)
    {
        var environment = new AppEnvironment();
        environment.Set("env", environmentName);
        var session = Session.FromRequest(RequestWithCookie(null), Configuration());
        session.Set("step", 1);

        var cookie = AppEnvironment.WithInstance(environment, () => Assert.Single(session.SaveInto(Response.Ok()).Cookies));

        Assert.Equal(secure, cookie.Options.Secure);
    }

    [Fact]
    public void AnEmptyNamespaceIsRefused() =>
        Assert.Throws<ArgumentException>(() => new SessionConfiguration(@namespace: ""));

    sealed class RecordingStore : ISessionStore
    {
        public List<string> Reads { get; } = [];

        public string? Read(string id)
        {
            Reads.Add(id);
            return """{"cube":{"cart":"desk"}}""";
        }

        public void Create(string id, string payload) { }

        public bool Update(string id, string payload) => true;

        public void Destroy(string id) { }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("../../etc/passwd")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg")]
    public void AMalformedSessionIdNeverReachesTheStore(string forged)
    {
        var store = new RecordingStore();
        var session = Session.FromRequest(RequestWithCookie(forged), Configuration(store));

        Assert.Null(session.Get("cart"));
        Assert.NotEqual(forged, session.Id);
        Assert.Matches("^[0-9a-f]{64}$", session.Id);
        Assert.Empty(store.Reads);
    }

    [Fact]
    public void AHugeSessionCookieNeverReachesTheStore()
    {
        var store = new RecordingStore();

        Session.FromRequest(RequestWithCookie(new string('a', 64 * 1024)), Configuration(store)).Get("cart");

        Assert.Empty(store.Reads);
    }

    [Fact]
    public void AWellFormedSessionIdIsReadFromTheStore()
    {
        var store = new RecordingStore();
        var id = new string('f', 64);

        var session = Session.FromRequest(RequestWithCookie(id), Configuration(store));

        Assert.Equal(("desk", id), (session.Get("cart"), session.Id));
        Assert.Equal([id], store.Reads);
    }
}
