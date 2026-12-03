using System.Net;
using System.Text;
using System.Web;
using Cube.Core.Exceptions;
using Cube.Env.Caches;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Security;
using Cube.Security.IdentityProviders;
using Cube.Tests.Env.Caches;
using Cube.Web.Http;

namespace Cube.Tests.Security;

public sealed class FakeIdentityProvider : HttpMessageHandler
{
    public const string Issuer = "https://id.shop.test";

    public string DiscoveredIssuer { get; set; } = Issuer;

    public string TokenAnswer { get; set; } = """{"access_token":"ada-access","token_type":"Bearer"}""";

    public HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;

    public int DiscoveryCalls { get; private set; }

    public Dictionary<string, string> LastTokenRequest { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path == OpenIdConnectProvider.DiscoveryPath)
        {
            DiscoveryCalls++;
            return Json(HttpStatusCode.OK, $$"""
                {"issuer":"{{DiscoveredIssuer}}","authorization_endpoint":"{{Issuer}}/authorize","token_endpoint":"{{Issuer}}/token","userinfo_endpoint":"{{Issuer}}/userinfo"}
                """);
        }

        if (path == "/token")
        {
            var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(cancellationToken));
            foreach (var key in form.AllKeys)
                LastTokenRequest[key!] = form[key]!;

            return Json(TokenStatus, TokenAnswer);
        }

        var isAda = request.Headers.Authorization?.ToString() == "Bearer ada-access";
        return isAda
            ? Json(HttpStatusCode.OK, """{"sub":"ada-42","email":"ada@shop.test","email_verified":"true","name":"Ada"}""")
            : Json(HttpStatusCode.Unauthorized, "{}");
    }

    static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

public sealed class TestOpenIdConnectProvider(FakeIdentityProvider identityProvider, Cache cache)
    : OpenIdConnectProvider("shop-id", FakeIdentityProvider.Issuer, "cube-client", "cube-secret", "https://app.shop.test/sso/callback", cache: cache)
{
    protected override HttpClient CreateClient() => new(identityProvider);
}

public sealed class SingleSignOnTests
{
    readonly FakeIdentityProvider identityProvider = new();
    readonly Cache cache = TestCaches.Memory();
    readonly Session session = new(new SessionConfiguration(store: new MemorySessionStore()));

    SingleSignOn SingleSignOn() => new(new SingleSignOnConfiguration(new TestOpenIdConnectProvider(identityProvider, cache)), session);

    async Task<(string State, Dictionary<string, string?> Query)> StartRedirect()
    {
        var response = await SingleSignOn().Redirect("shop-id");
        Assert.Equal(StatusCode.Found, response.Status);

        var location = new Uri(response.GetHeader("Location")!);
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal($"{FakeIdentityProvider.Issuer}/authorize", location.GetLeftPart(UriPartial.Path));
        return (query["state"]!, query.AllKeys.ToDictionary(key => key!, key => query[key]));
    }

    static Request CallbackRequest(string? state, string? code) =>
        new("GET", "/sso/callback", query: new Dictionary<string, object?> { ["state"] = state, ["code"] = code });

    [Fact]
    public async Task RedirectsToTheProviderWithAPkceChallenge()
    {
        var (state, query) = await StartRedirect();

        Assert.Matches("^[0-9a-f]{32}$", state);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("cube-client", query["client_id"]);
        Assert.Equal("https://app.shop.test/sso/callback", query["redirect_uri"]);
        Assert.Equal("openid email profile", query["scope"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.NotEmpty(query["code_challenge"]!);
    }

    [Fact]
    public async Task TheCallbackTurnsTheCodeIntoAnIdentity()
    {
        var (state, _) = await StartRedirect();

        var identity = await SingleSignOn().Callback(CallbackRequest(state, "the-code"), "shop-id");

        Assert.Equal(new ExternalIdentity("shop-id", "ada-42", "ada@shop.test", true, "Ada", identity!.Raw), identity);
        Assert.Equal("ada@shop.test", identity.Raw!["email"]);
        Assert.Equal(("authorization_code", "the-code", "cube-secret"), (identityProvider.LastTokenRequest["grant_type"], identityProvider.LastTokenRequest["code"], identityProvider.LastTokenRequest["client_secret"]));
        Assert.NotEmpty(identityProvider.LastTokenRequest["code_verifier"]);
        Assert.Equal(1, identityProvider.DiscoveryCalls);
    }

    [Fact]
    public async Task ACallbackIsUsedOnce()
    {
        var (state, _) = await StartRedirect();
        await SingleSignOn().Callback(CallbackRequest(state, "the-code"), "shop-id");

        Assert.Null(await SingleSignOn().Callback(CallbackRequest(state, "the-code"), "shop-id"));
    }

    [Theory]
    [InlineData("wrong-state", "the-code")]
    [InlineData(null, "the-code")]
    [InlineData("right", "")]
    [InlineData("right", null)]
    public async Task RefusesACallbackWithoutTheRightStateOrACode(string? state, string? code)
    {
        var (expectedState, _) = await StartRedirect();

        Assert.Null(await SingleSignOn().Callback(CallbackRequest(state == "right" ? expectedState : state, code), "shop-id"));
    }

    [Fact]
    public async Task ARefusedCodeIsNoIdentityButAnotherErrorThrows()
    {
        identityProvider.TokenStatus = HttpStatusCode.BadRequest;
        identityProvider.TokenAnswer = """{"error":"invalid_grant"}""";
        var (state, _) = await StartRedirect();
        Assert.Null(await SingleSignOn().Callback(CallbackRequest(state, "used-code"), "shop-id"));

        identityProvider.TokenAnswer = """{"error":"invalid_client","error_description":"Unknown client"}""";
        (state, _) = await StartRedirect();
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SingleSignOn().Callback(CallbackRequest(state, "the-code"), "shop-id"));
        Assert.Contains("[400] without an access token: invalid_client Unknown client", exception.Message);
    }

    [Fact]
    public async Task RefusesADiscoveryDocumentOfAnotherIssuer()
    {
        identityProvider.DiscoveredIssuer = "https://evil.test";

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(StartRedirect);
        Assert.Contains("[https://evil.test]", exception.Message);
    }

    [Fact]
    public async Task AnUnknownProviderIsNotFound()
    {
        var exception = await Assert.ThrowsAsync<ResponseException>(() => SingleSignOn().Redirect("nobody"));
        Assert.Equal(StatusCode.NotFound, exception.Response.Status);
    }
}
