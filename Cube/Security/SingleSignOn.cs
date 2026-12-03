using System.Security.Cryptography;
using System.Text;
using Cube.Core;
using Cube.Core.Exceptions;
using Cube.Env.Sessions;
using Cube.Security.IdentityProviders;
using Cube.Web.Http;

namespace Cube.Security;

public sealed class SingleSignOn(SingleSignOnConfiguration configuration, Session? session = null) : Component<SingleSignOn>
{
    SessionNamespace Storage => (session ?? Session.Instance).Namespace(typeof(SingleSignOn).FullName!);

    public AuthorizationCodeProvider? GetProvider(string name) =>
        configuration.Providers.FirstOrDefault(provider => provider.Name == name);

    public Task<Response> Redirect(string providerName) => Redirect(ProviderNamed(providerName));

    public async Task<Response> Redirect(AuthorizationCodeProvider provider)
    {
        var pending = await provider.Authorize();
        Storage.Set(PendingKey(provider), new Dictionary<string, object?>
        {
            ["url"] = pending.Url,
            ["state"] = pending.State,
            ["code_verifier"] = pending.CodeVerifier,
        });

        return Response.Found(pending.Url);
    }

    public Task<ExternalIdentity?> Callback(Request request, string providerName) => Callback(request, ProviderNamed(providerName));

    public async Task<ExternalIdentity?> Callback(Request request, AuthorizationCodeProvider provider)
    {
        var key = PendingKey(provider);
        var stored = Storage.Get(key) as IReadOnlyDictionary<string, object?>;
        Storage.Unset(key);

        if (stored?.GetValueOrDefault("state") is not string expectedState || stored.GetValueOrDefault("url") is not string url)
            return null;

        var isExpectedState = request.Query.GetValueOrDefault("state") is string state
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState));
        if (!isExpectedState)
            return null;
        if (request.Query.GetValueOrDefault("code") is not string { Length: > 0 } code)
            return null;

        return await provider.Identify(code, new PendingAuthorization(url, expectedState, stored.GetValueOrDefault("code_verifier") as string));
    }

    AuthorizationCodeProvider ProviderNamed(string name) =>
        GetProvider(name) ?? throw new ResponseException(Response.NotFound($"No identity provider named [{name}]"));

    static string PendingKey(AuthorizationCodeProvider provider) => $"pending-{provider.Name}";
}
