[← Remember me](./23-remember-me.md) · [Contents](./README.md) · [Rate limiting →](./25-rate-limiting.md)

# Single sign-on

`SingleSignOn` logs users in through an OAuth 2 authorization code flow with PKCE.
`OpenIdConnectProvider` reads the endpoints from the discovery document of its issuer (cached a
day) and the identity from the userinfo endpoint:

```csharp
new SingleSignOnConfiguration(
    OpenIdConnectProvider.Google(Env("GOOGLE_CLIENT_ID")!, Env("GOOGLE_CLIENT_SECRET")!, "https://shop.test/sso/google/callback"))

public Task<Response> Redirect(Request request, SingleSignOn sso) => sso.Redirect("google");

public async Task<Response> Callback(Request request, SingleSignOn sso, Authentication authentication)
{
    if (await sso.Callback(request, "google") is not { EmailVerified: true } identity)
        return Response.Unauthorized();

    var customer = Customer.FindOrCreate(new() { ["email"] = identity.Email });
    authentication.Login(customer);
    return Response.Found("/");
}
```

`Callback()` answers `null` when the state does not match the one kept in the session, when the
code is missing or when the provider refuses it, and throws when the provider answers anything
else. A provider without discovery extends `AuthorizationCodeProvider` with its endpoints and
`IdentityOf()`. An unknown provider name answers `404`.

[← Remember me](./23-remember-me.md) · [Contents](./README.md) · [Rate limiting →](./25-rate-limiting.md)
