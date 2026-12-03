using Cube.Env.Configuration;
using Cube.Helpers;

namespace Cube.Web.Http;

public sealed class CorsConfiguration : ConfigurationElement<CorsConfiguration>
{
    public CorsConfiguration(string[]? allowedOrigins = null, string? allowHeaders = null, bool? allowCredentials = null, int maxAge = 86400)
    {
        AllowedOrigins = allowedOrigins
            ?? (EnvironmentHelpers.Env("CORS_ALLOWED_ORIGINS") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        AllowHeaders = allowHeaders ?? EnvironmentHelpers.Env("CORS_ALLOWED_HEADERS") ?? "Content-Type, x-requested-with";
        AllowCredentials = allowCredentials ?? EnvironmentHelpers.Env("CORS_ALLOWED_CREDENTIALS")?.ToLowerInvariant() is "1" or "true" or "on" or "yes";
        MaxAge = maxAge;
    }

    public IReadOnlyList<string> AllowedOrigins { get; }

    public string AllowHeaders { get; }

    public bool AllowCredentials { get; }

    public int MaxAge { get; }

    public bool AllowsAnyOrigin => AllowedOrigins.Contains("*");

    public string? GetAllowedOrigin(string? origin) => origin switch
    {
        _ when AllowsAnyOrigin => "*",
        not null when AllowedOrigins.Contains(origin) => origin,
        _ => null,
    };
}
