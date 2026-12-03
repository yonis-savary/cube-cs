using System.Buffers.Text;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cube.Security.IdentityProviders;

public abstract class AuthorizationCodeProvider
{
    readonly string clientSecret;
    readonly Lazy<HttpClient> client;

    protected AuthorizationCodeProvider(string name, string clientId, string clientSecret, string redirectUri, IReadOnlyList<string>? scopes = null)
    {
        Name = name;
        ClientId = clientId;
        this.clientSecret = clientSecret;
        RedirectUri = redirectUri;
        Scopes = scopes ?? [];
        client = new Lazy<HttpClient>(CreateClient);
    }

    public string Name { get; }

    public string ClientId { get; }

    public string RedirectUri { get; }

    public IReadOnlyList<string> Scopes { get; }

    protected virtual IReadOnlyList<string> RefusedCodeErrors => ["invalid_grant"];

    protected HttpClient Client => client.Value;

    protected abstract Task<string> GetAuthorizationEndpoint();

    protected abstract Task<string> GetTokenEndpoint();

    protected abstract Task<ExternalIdentity> IdentityOf(string accessToken);

    protected virtual IReadOnlyDictionary<string, string> GetAuthorizationParameters() => new Dictionary<string, string>();

    protected virtual HttpClient CreateClient()
    {
        var created = new HttpClient();
        created.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        created.DefaultRequestHeaders.UserAgent.ParseAdd("Cube");
        return created;
    }

    public async Task<PendingAuthorization> Authorize()
    {
        var state = RandomNumberGenerator.GetHexString(32, lowercase: true);
        var codeVerifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        var parameters = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = ClientId,
            ["redirect_uri"] = RedirectUri,
            ["scope"] = string.Join(' ', Scopes),
            ["state"] = state,
            ["code_challenge"] = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier))),
            ["code_challenge_method"] = "S256",
        };
        foreach (var (key, value) in GetAuthorizationParameters())
            parameters.TryAdd(key, value);

        var endpoint = await GetAuthorizationEndpoint();
        var separator = endpoint.Contains('?') ? '&' : '?';
        var query = string.Join('&', parameters.Select(parameter => $"{Uri.EscapeDataString(parameter.Key)}={Uri.EscapeDataString(parameter.Value)}"));

        return new PendingAuthorization($"{endpoint}{separator}{query}", state, codeVerifier);
    }

    public async Task<ExternalIdentity?> Identify(string code, PendingAuthorization pending)
    {
        var parameters = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["client_id"] = ClientId,
            ["client_secret"] = clientSecret,
        };
        if (pending.CodeVerifier is { } codeVerifier)
            parameters["code_verifier"] = codeVerifier;

        using var response = await Client.PostAsync(await GetTokenEndpoint(), new FormUrlEncodedContent(parameters));
        var token = await JsonOf(response, "token endpoint");

        if (StringOf(token, "access_token") is { } accessToken)
            return await IdentityOf(accessToken);

        var error = StringOf(token, "error");
        if (error is not null && RefusedCodeErrors.Contains(error))
            return null;

        throw new InvalidOperationException(
            $"{Name} token endpoint answered [{(int)response.StatusCode}] without an access token: {error ?? "no error code"} {StringOf(token, "error_description")}".TrimEnd());
    }

    protected static HttpRequestMessage WithBearer(HttpMethod method, string url, string accessToken)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    protected async Task<JsonElement> JsonOf(HttpResponseMessage response, string endpoint)
    {
        var body = await response.Content.ReadAsStringAsync();
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
                return document.RootElement.Clone();
        }
        catch (JsonException)
        {
        }

        throw new InvalidOperationException($"{Name} {endpoint} answered [{(int)response.StatusCode}] with a body that is not a JSON object");
    }

    protected static string? StringOf(JsonElement json, string property) =>
        json.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
