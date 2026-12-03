using Cube.Env.Configuration;
using Microsoft.AspNetCore.Http;

namespace Cube.Security;

public sealed class RememberMeConfiguration(
    string cookieName = "remember-me-token",
    TimeSpan? cookieDuration = null,
    bool refreshTokenOnRemember = true,
    bool cookieSecure = true,
    bool cookieHttpOnly = true,
    string cookiePath = "/",
    SameSiteMode cookieSameSite = SameSiteMode.Lax) : ConfigurationElement<RememberMeConfiguration>
{
    public string CookieName { get; } = cookieName;

    public TimeSpan CookieDuration { get; } = cookieDuration ?? TimeSpan.FromDays(14);

    public bool RefreshTokenOnRemember { get; } = refreshTokenOnRemember;

    public bool CookieSecure { get; } = cookieSecure;

    public bool CookieHttpOnly { get; } = cookieHttpOnly;

    public string CookiePath { get; } = cookiePath;

    public SameSiteMode CookieSameSite { get; } = cookieSameSite;
}
