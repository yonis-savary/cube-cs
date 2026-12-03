using System.Collections.Concurrent;
using Cube.Core;

namespace Cube.Env.Caches.Drivers;

[Shared]
public sealed class MemoryCacheDriver : Component<MemoryCacheDriver>, ICacheDriver
{
    readonly ConcurrentDictionary<string, CachedEntry> entries = new();
    readonly Lock incrementLock = new();

    public string? Get(string key) => Find(key)?.Payload;

    public void Set(string key, string payload, TimeSpan timeToLive) => entries[key] = CachedEntry.From(key, payload, timeToLive);

    public void Delete(string key) => entries.TryRemove(key, out _);

    public long Increment(string key, long by, TimeSpan timeToLive)
    {
        lock (incrementLock)
        {
            var entry = (Find(key) ?? CachedEntry.From(key, "0", timeToLive)).Incremented(by);
            entries[key] = entry;
            return long.Parse(entry.Payload, System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public IReadOnlyList<string> Clear(string keyPrefix)
    {
        var removed = entries.Keys.Where(key => key.StartsWith(keyPrefix, StringComparison.Ordinal)).ToList();
        foreach (var key in removed)
            entries.TryRemove(key, out _);

        return removed;
    }

    CachedEntry? Find(string key)
    {
        if (!entries.TryGetValue(key, out var entry))
            return null;
        if (entry.IsAlive())
            return entry;

        entries.TryRemove(KeyValuePair.Create(key, entry));
        return null;
    }
}
