using Cube.Env.Configuration;
using Cube.Web.Http;

namespace Cube.Web.Websockets;

public sealed class WebsocketConfiguration(
    IEnumerable<string>? allowedOrigins = null,
    int? maxMessagesPerMinute = 600,
    int maxMessageSize = 64 * 1024,
    TimeSpan? keepAliveInterval = null) : ConfigurationElement<WebsocketConfiguration>
{
    public IReadOnlyList<string> AllowedOrigins { get; } = [.. allowedOrigins ?? CorsConfiguration.Resolve().AllowedOrigins];

    public int? MaxMessagesPerMinute { get; } = maxMessagesPerMinute;

    public int MaxMessageSize { get; } = maxMessageSize;

    public TimeSpan KeepAliveInterval { get; } = keepAliveInterval ?? TimeSpan.FromSeconds(30);

    public bool AllowsOrigin(string? origin) =>
        string.IsNullOrEmpty(origin) || AllowedOrigins.Contains("*") || AllowedOrigins.Contains(origin);
}
