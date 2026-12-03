using Cube.Env.Configuration;
using Cube.Env.Sessions.Stores;
using Microsoft.AspNetCore.Http;

namespace Cube.Env.Sessions;

public sealed class SessionConfiguration(
    string @namespace = "cube",
    ISessionStore? store = null,
    string cookieName = "cube_session",
    SameSiteMode sameSite = SameSiteMode.Lax,
    bool? secureCookie = null) : ConfigurationElement<SessionConfiguration>
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(24);

    public string Namespace { get; } = @namespace != "" ? @namespace : throw new ArgumentException("A session namespace cannot be empty", nameof(@namespace));

    public ISessionStore Store { get; } = store ?? MemorySessionStore.Instance;

    public string CookieName { get; } = cookieName;

    public SameSiteMode SameSite { get; } = sameSite;

    public bool? SecureCookie { get; } = secureCookie;
}
