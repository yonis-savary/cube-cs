using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cube.Env.Caches;
using Cube.Helpers;

namespace Cube.Security.IdentityProviders;

public class OpenIdConnectProvider(
    string name,
    string issuer,
    string clientId,
    string clientSecret,
    string redirectUri,
    IReadOnlyList<string>? scopes = null,
    Cache? cache = null) : AuthorizationCodeProvider(name, clientId, clientSecret, redirectUri, scopes ?? ["openid", "email", "profile"])
{
    public const string DiscoveryPath = "/.well-known/openid-configuration";

    public string Issuer { get; } = issuer;

    public static OpenIdConnectProvider Google(string clientId, string clientSecret, string redirectUri, string name = "google") =>
        new(name, "https://accounts.google.com", clientId, clientSecret, redirectUri);

    protected override Task<string> GetAuthorizationEndpoint() => GetEndpoint("authorization_endpoint");

    protected override Task<string> GetTokenEndpoint() => GetEndpoint("token_endpoint");

    protected override async Task<ExternalIdentity> IdentityOf(string accessToken)
    {
        using var request = WithBearer(HttpMethod.Get, await GetEndpoint("userinfo_endpoint"), accessToken);
        using var response = await Client.SendAsync(request);
        var claims = response.IsSuccessStatusCode ? await JsonOf(response, "userinfo endpoint") : default;

        var subject = claims.ValueKind == JsonValueKind.Object ? StringOf(claims, "sub") : null;
        if (subject is null)
            throw new InvalidOperationException($"{Name} userinfo endpoint answered [{(int)response.StatusCode}] without a subject");

        var emailVerified = claims.TryGetProperty("email_verified", out var verified)
            && (verified.ValueKind == JsonValueKind.True || verified is { ValueKind: JsonValueKind.String } && verified.GetString() == "true");

        return new ExternalIdentity(Name, subject, StringOf(claims, "email"), emailVerified, StringOf(claims, "name"),
            (IReadOnlyDictionary<string, object?>)JsonHelpers.FromJson(claims)!);
    }

    protected async Task<string> GetEndpoint(string key) =>
        StringOf(await GetDiscoveryDocument(), key)
            ?? throw new InvalidOperationException($"{Name} discovery document has no [{key}]");

    protected async Task<JsonElement> GetDiscoveryDocument()
    {
        var discoveries = (cache ?? Cache.Instance).Child("openid-connect-discovery");
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Issuer)));
        if (await discoveries.GetAsync<string>(key) is { } cached)
            return JsonDocument.Parse(cached).RootElement.Clone();

        var url = Issuer.TrimEnd('/') + DiscoveryPath;
        using var response = await Client.GetAsync(url);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"{Name} discovery document [{url}] answered [{(int)response.StatusCode}]");

        var document = await JsonOf(response, "discovery document");

        // OpenID Connect Discovery 1.0 §4.3: a document announcing another issuer must not be used
        var announced = StringOf(document, "issuer");
        if (announced != Issuer)
            throw new InvalidOperationException($"{Name} discovery document announces the issuer [{announced ?? "none"}], expected [{Issuer}]");

        await discoveries.SetAsync(key, document.GetRawText(), TimeSpan.FromDays(1));
        return document;
    }
}
