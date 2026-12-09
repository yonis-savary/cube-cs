[← Sessions](./20-sessions.md) · [Contents](./README.md) · [User storage →](./22-user-storage.md)

# Authentication

`Authentication` keeps the logged user in its own session namespace. Declare its provider in your
configuration:

```csharp
new AuthenticationConfiguration(new PasswordAuthentication(typeof(Customer), ["email", "login"], "password"))
```

Then, in a controller:

```csharp
public async Task<Response> Login(LoginRequest request)
{
    if (!await Authentication.Instance.AttemptAsync(request.Validated<string>("login")!, request.Validated<string>("password")))
        return Response.Unauthorized("Wrong login or password");

    return Response.Json(Authentication.Instance.User<Customer>());
}
```

`Login(user)` and `LoginById(id)` log a user in without credentials, `Logout()` forgets them, and
both regenerate the session id. `IsLogged()`, `User()`, `User<TUser>()` and `UserId()` read the
logged user back, rebuilt from the session without a query: the credential fields of the provider
are never stored.

## Refreshing the logged user

The session keeps the user as it was at login: a role you remove, or a user you ban, still shows in
an open session. `Refresh()` reads the user again from the provider and stores it in the session;
when the provider no longer finds them, it logs them out and answers `false`:

```csharp
public Response UpdateProfile(UpdateProfileRequest request, Authentication authentication)
{
    authentication.User<Customer>().Merge(request).Save();
    authentication.Refresh();                         // the session now holds the new name and email

    return Response.NoContent();
}
```

cube-cs does not refresh the user on every request, which would cost a query each time. Call
`Refresh()` (or `RefreshAsync()`) where it matters: after the user edits their own profile, or in a
middleware guarding sensitive routes, so a revoked permission or a deleted user takes effect there.
It changes the session of the current request only.

## Providers

| Provider | Does |
|---|---|
| `ModelAuthentication(typeof(Customer))` | finds users by primary key, checks nothing |
| `PasswordAuthentication(model, loginFields, passwordField)` | `Attempt()` checks a password hash made by `HashPassword()` |
| your class implementing `IVerifiesBearerTokens` | `UserByBearerToken()` answers the user of a token |

`Attempt()`, `AttemptBearerToken()` and `LoginById()` have `Async` twins, which `BearerAuthentication`
and `RememberMe` use: the built-in providers then read the database without holding a thread. A
provider of your own implements `UserById`, `Attempt` and `UserByBearerToken`; `UserByIdAsync`,
`AttemptAsync` and `UserByBearerTokenAsync` default to them. A subclass of `ModelAuthentication`
changes how a user is found by overriding `UserByIdCore(async, id)`.

`PasswordAuthentication.HashPassword(password)` hashes with the `PasswordHasher` of ASP.NET Core
Identity: PBKDF2-HMAC-SHA512 with a random salt and 210 000 iterations, the count OWASP recommends.
The hash holds its own salt and iteration count, so a hash made with fewer iterations still verifies.
It is 84 characters long: give the password column room for it. An unknown login still runs
one verification, so a response time does not tell which logins exist. A login matching more than
one user is refused: keep the values of the `loginFields` disjoint, for instance by refusing a
username shaped like an email, or a user could register another's email as their username and
lock them out.

## Middlewares

| Middleware | Does |
|---|---|
| `BearerAuthentication` | logs in the user of an `Authorization: Bearer` token for this request only; a refused token answers `401` with `WWW-Authenticate: Bearer error="invalid_token"` |
| `CrossOriginProtection` | refuses `POST`, `PUT`, `PATCH` and `DELETE` sent from another site, `403` |
| `AuthenticationMiddleware<TSelf>` | your permission check, with `Guard()` |

`CrossOriginProtection` lets a request through when `Sec-Fetch-Site` says `same-origin` or
`none`, or when its `Origin` is listed in `CrossOriginProtectionConfiguration(trustedOrigins)`.
Without `Sec-Fetch-Site`, it compares `Origin` with `Host`, and lets through the clients that send
no `Origin` at all. Together with the `SameSite=Lax` session cookie, it replaces CSRF tokens.
As a common middleware, it covers the `Handle()` of a `WebApi` only when that API answers `true` to
`UseCommonMiddlewares()`, see [Claiming a request](./12-controllers-and-responses.md#claiming-a-request).

A permission middleware answers the permissions of the current user, and the response for those
missing:

```csharp
public sealed class StaffOnly : AuthenticationMiddleware<StaffOnly>
{
    public override IEnumerable<string> GetUserPermissions() => Authentication.Instance.User<Staff>().Permissions;

    public override Response GetErrorResponse(IReadOnlyList<string> missingPermissions) => Response.Forbidden();
}

StaffOnly.Guard(["products.read"], router =>
{
    router.AddRoutes(Route.Get("/products", List));
    StaffOnly.Guard(["products.write"], nested => nested.AddRoutes(Route.Post("/products", Store)), router);
});                                                          // POST /products needs both permissions
```

[← Sessions](./20-sessions.md) · [Contents](./README.md) · [User storage →](./22-user-storage.md)
