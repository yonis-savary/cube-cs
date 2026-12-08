[← User storage](./22-user-storage.md) · [Contents](./README.md) · [Single sign-on →](./24-single-sign-on.md)

# Remember me

`RememberMe` keeps a user logged across sessions with a cookie. Register the user when they log
in, and put the middleware on the routes that should recognize them:

```csharp
public Response Login(LoginRequest request, Authentication authentication, RememberMe rememberMe)
{
    if (!authentication.Attempt(request.Validated<string>("email")!, request.Validated<string>("password")))
        return Response.Unauthorized();

    return rememberMe.Register(authentication.User(), Response.Ok());
}

router.Group("/", [typeof(RememberMe)], function: routes => { /* ... */ });
```

On a request without a logged user, the middleware reads the cookie, logs its user back in and,
by default, replaces the token with a new one. `Forget(request, response)` drops the token of a
request and expires its cookie; `ForgetUser(user)` invalidates every token of a user, on every
device. Tokens are kept in the `Cache`, hashed. `RegisterAsync()`, `ForgetAsync()` and
`ForgetUserAsync()` do the same with the async cache, which the middleware uses.

`Authentication.Logout()` drops the token of the current request, so the next visit is not logged
back in, whether or not the logout route is behind the middleware. Behind it, the response also
expires the cookie.

| `RememberMeConfiguration` option | Default |
|---|---|
| `cookieName` | `remember-me-token` |
| `cookieDuration` | 14 days |
| `refreshTokenOnRemember` | `true` |
| `cookieSecure`, `cookieHttpOnly` | `true` |
| `cookiePath`, `cookieSameSite` | `/`, `Lax` |

[← User storage](./22-user-storage.md) · [Contents](./README.md) · [Single sign-on →](./24-single-sign-on.md)
