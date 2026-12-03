using System.Collections.Concurrent;
using Cube.Core;

namespace Cube.Env.Sessions.Stores;

[Shared]
public sealed class MemorySessionStore(TimeSpan? lifetime = null) : Component<MemorySessionStore>, ISessionStore
{
    readonly ConcurrentDictionary<string, StoredSession> sessions = new();

    public TimeSpan Lifetime { get; } = lifetime ?? SessionConfiguration.DefaultLifetime;

    public string? Read(string id) =>
        sessions.TryGetValue(id, out var stored) && IsAlive(stored) ? stored.Payload : null;

    public void Create(string id, string payload)
    {
        foreach (var (expiredId, _) in sessions.Where(entry => !IsAlive(entry.Value)))
            sessions.TryRemove(expiredId, out _);

        sessions[id] = new StoredSession(payload, DateTime.UtcNow);
    }

    public bool Update(string id, string payload)
    {
        if (Read(id) is null)
            return false;

        sessions[id] = new StoredSession(payload, DateTime.UtcNow);
        return true;
    }

    public void Destroy(string id) => sessions.TryRemove(id, out _);

    bool IsAlive(StoredSession stored) => DateTime.UtcNow - stored.UpdatedAt <= Lifetime;

    sealed record StoredSession(string Payload, DateTime UpdatedAt);
}
