using Cube.Env.Configuration;
using Cube.Web.Http;
using Cube.Web.Websockets.Relays;

namespace Cube.Web.Websockets;

public sealed class WebsocketConfiguration(
    IEnumerable<string>? allowedOrigins = null,
    int? maxMessagesPerMinute = 600,
    int maxMessageSize = 64 * 1024,
    TimeSpan? keepAliveInterval = null,
    IWebsocketRelay? relay = null) : ConfigurationElement<WebsocketConfiguration>
{
    public IWebsocketRelay Relay { get; } = relay ?? new LocalWebsocketRelay();

    public IReadOnlyList<string> AllowedOrigins { get; } = [.. allowedOrigins ?? CorsConfiguration.Resolve().AllowedOrigins];

    public int? MaxMessagesPerMinute { get; } = maxMessagesPerMinute;

    public int MaxMessageSize { get; } = maxMessageSize;

    public TimeSpan KeepAliveInterval { get; } = keepAliveInterval ?? TimeSpan.FromSeconds(30);

    public bool AllowsOrigin(string? origin) =>
        string.IsNullOrEmpty(origin) || AllowedOrigins.Contains("*") || AllowedOrigins.Contains(origin);
}
