using System.Globalization;

namespace Cube.Env.Caches;

internal sealed record CachedEntry(string Key, string Payload, DateTime? ExpiresAt)
{
    public static CachedEntry From(string key, string payload, TimeSpan timeToLive) =>
        new(key, payload, timeToLive == Cache.Permanent ? null : DateTime.UtcNow + timeToLive);

    public bool IsAlive() => ExpiresAt is not { } expiresAt || DateTime.UtcNow < expiresAt;

    public CachedEntry Incremented(long by)
    {
        if (!long.TryParse(Payload, NumberStyles.Integer, CultureInfo.InvariantCulture, out var counter))
            throw new InvalidOperationException($"Cannot increment cache entry [{Key}]: it holds [{Payload}], not an integer");

        return this with { Payload = (counter + by).ToString(CultureInfo.InvariantCulture) };
    }
}
