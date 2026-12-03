using StackExchange.Redis;

namespace Cube.Env.Sessions.Stores;

public sealed class RedisSessionStore(string? host = null, int port = 6379, string? password = null, TimeSpan? lifetime = null, string prefix = "cube_session:")
    : ISessionStore, IDisposable
{
    readonly RedisConnection connection = new("SESSION", host, port, password);

    public TimeSpan Lifetime { get; } = lifetime ?? SessionConfiguration.DefaultLifetime;

    public string Prefix { get; } = prefix;

    public string? Read(string id) => connection.Database.StringGet(Key(id)) is { HasValue: true } payload ? (string)payload! : null;

    public void Create(string id, string payload) => connection.Database.StringSet(Key(id), payload, Lifetime);

    public bool Update(string id, string payload) => connection.Database.StringSet(Key(id), payload, Lifetime, When.Exists);

    public void Destroy(string id) => connection.Database.KeyDelete(Key(id));

    public async Task<string?> ReadAsync(string id) =>
        await (await connection.GetDatabaseAsync()).StringGetAsync(Key(id)) is { HasValue: true } payload ? (string)payload! : null;

    public async Task CreateAsync(string id, string payload) => await (await connection.GetDatabaseAsync()).StringSetAsync(Key(id), payload, Lifetime);

    public async Task<bool> UpdateAsync(string id, string payload) =>
        await (await connection.GetDatabaseAsync()).StringSetAsync(Key(id), payload, Lifetime, When.Exists);

    public async Task DestroyAsync(string id) => await (await connection.GetDatabaseAsync()).KeyDeleteAsync(Key(id));

    public void Dispose() => connection.Dispose();

    string Key(string id) => $"{Prefix}{id}";
}
