using System.Text.Json;
using Cube.Core;
using Cube.Helpers;

namespace Cube.Env.Caches;

[Shared]
public sealed class Cache(ICacheDriver driver, string? prefix = null) : Component<Cache>, IHasDefaultInstance<Cache>
{
    public static readonly TimeSpan Permanent = TimeSpan.Zero;

    public static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromDays(31);

    public ICacheDriver Driver { get; } = driver;

    public string? Prefix { get; } = prefix;

    public static Cache GetDefaultInstance() => new(CacheConfiguration.Resolve().Driver);

    public string Key(string key) => Prefix is null ? key : $"{Prefix}-{key}";

    public object? Get(string key, object? @default = null) =>
        Driver.Get(Key(key)) is { } payload ? JsonHelpers.Parse(payload) : @default;

    public T? Get<T>(string key, T? @default = default) =>
        Driver.Get(Key(key)) is { } payload ? JsonSerializer.Deserialize<T>(payload) : @default;

    public bool Has(string key) => Driver.Get(Key(key)) is not null;

    public T Set<T>(string key, T value, TimeSpan? timeToLive = null)
    {
        Driver.Set(Key(key), JsonSerializer.Serialize(value), timeToLive ?? DefaultTimeToLive);
        return value;
    }

    public T GetOrSet<T>(string key, Func<T> value, TimeSpan? timeToLive = null) =>
        Driver.Get(Key(key)) is { } payload
            ? JsonSerializer.Deserialize<T>(payload)!
            : Set(key, value(), timeToLive);

    public long Increment(string key, long by = 1, TimeSpan? timeToLive = null) =>
        Driver.Increment(Key(key), by, timeToLive ?? DefaultTimeToLive);

    public void Delete(string key) => Driver.Delete(Key(key));

    public IReadOnlyList<string> Clear() => Driver.Clear(Prefix is null ? "" : Key(""));

    public async Task<object?> GetAsync(string key, object? @default = null) =>
        await Driver.GetAsync(Key(key)) is { } payload ? JsonHelpers.Parse(payload) : @default;

    public async Task<T?> GetAsync<T>(string key, T? @default = default) =>
        await Driver.GetAsync(Key(key)) is { } payload ? JsonSerializer.Deserialize<T>(payload) : @default;

    public async Task<bool> HasAsync(string key) => await Driver.GetAsync(Key(key)) is not null;

    public async Task<T> SetAsync<T>(string key, T value, TimeSpan? timeToLive = null)
    {
        await Driver.SetAsync(Key(key), JsonSerializer.Serialize(value), timeToLive ?? DefaultTimeToLive);
        return value;
    }

    public async Task<T> GetOrSetAsync<T>(string key, Func<Task<T>> value, TimeSpan? timeToLive = null) =>
        await Driver.GetAsync(Key(key)) is { } payload
            ? JsonSerializer.Deserialize<T>(payload)!
            : await SetAsync(key, await value(), timeToLive);

    public Task<long> IncrementAsync(string key, long by = 1, TimeSpan? timeToLive = null) =>
        Driver.IncrementAsync(Key(key), by, timeToLive ?? DefaultTimeToLive);

    public Task DeleteAsync(string key) => Driver.DeleteAsync(Key(key));

    public Task<IReadOnlyList<string>> ClearAsync() => Driver.ClearAsync(Prefix is null ? "" : Key(""));

    public Cache Child(string name) => new(Driver, Key(name));
}
