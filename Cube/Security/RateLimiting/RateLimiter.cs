using System.Globalization;
using System.Text.RegularExpressions;
using Cube.Core;
using Cube.Env.Caches;

namespace Cube.Security.RateLimiting;

public abstract partial class RateLimiter
{
    protected abstract int Limit { get; }

    protected abstract TimeSpan Window { get; }

    public virtual string Name => WordStart().Replace(GetType().Name, "-$0").ToLowerInvariant();

    protected virtual Cache GetCache() => Cache.Instance.Child($"rate-limiter-{GetType().FullName}");

    protected virtual double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    protected virtual Task Sleep(TimeSpan duration) => Task.Delay(duration);

    public RateLimit Attempt(string key, int cost = 1) => SyncPath.Result(AttemptCore(false, key, cost));

    public Task<RateLimit> AttemptAsync(string key, int cost = 1) => AttemptCore(true, key, cost).AsTask();

    public async Task<RateLimit> Wait(string key, int cost = 1, TimeSpan? timeout = null)
    {
        var deadline = timeout is { } duration ? Now() + duration.TotalSeconds : double.PositiveInfinity;
        while (true)
        {
            var rateLimit = await AttemptAsync(key, cost);
            if (rateLimit.Allowed)
                return rateLimit;
            if (Now() + rateLimit.RetryAfter.TotalSeconds > deadline)
                throw new RateLimitTimeoutException($"Rate limiter [{GetType().FullName}] has no room for [{key}] before the {timeout!.Value.TotalSeconds}s timeout");

            await Sleep(rateLimit.RetryAfter);
        }
    }

    public TimeSpan AvailableIn(string key, int cost = 1) => SyncPath.Result(AvailableInCore(false, key, cost));

    public Task<TimeSpan> AvailableInAsync(string key, int cost = 1) => AvailableInCore(true, key, cost).AsTask();

    public void Clear(string key) => SyncPath.Wait(ClearCore(false, key));

    public Task ClearAsync(string key) => ClearCore(true, key).AsTask();

    async ValueTask<RateLimit> AttemptCore(bool async, string key, int cost)
    {
        AssertFits(cost);
        var now = Now();
        var (currentKey, previousKey) = WindowKeys(key, now);
        var cache = GetCache();

        var current = await Increment(async, cache, currentKey, cost);
        var previous = await Increment(async, cache, previousKey, 0);
        var estimated = Estimate(current, previous, now);
        if (estimated <= Limit)
            return ToRateLimit(true, (int)Math.Floor(Limit - estimated), 0, now);

        current = await Increment(async, cache, currentKey, -cost);
        var remaining = Math.Max(0, (int)Math.Floor(Limit - Estimate(current, previous, now)));
        return ToRateLimit(false, remaining, RetryAfter(current, previous, now, cost), now);
    }

    async ValueTask<TimeSpan> AvailableInCore(bool async, string key, int cost)
    {
        AssertFits(cost);
        var now = Now();
        var (currentKey, previousKey) = WindowKeys(key, now);
        var cache = GetCache();
        var current = await Increment(async, cache, currentKey, 0);
        var previous = await Increment(async, cache, previousKey, 0);

        return Estimate(current, previous, now) + cost <= Limit
            ? TimeSpan.Zero
            : TimeSpan.FromSeconds(RetryAfter(current, previous, now, cost));
    }

    async ValueTask ClearCore(bool async, string key)
    {
        var (currentKey, previousKey) = WindowKeys(key, Now());
        var cache = GetCache();
        foreach (var windowKey in new[] { currentKey, previousKey })
        {
            if (async)
                await cache.DeleteAsync(windowKey);
            else
                cache.Delete(windowKey);
        }
    }

    // Adding 0 reads a counter, and creates it with the window's lifetime when missing
    async ValueTask<long> Increment(bool async, Cache cache, string windowKey, long by) =>
        async ? await cache.IncrementAsync(windowKey, by, 2 * Window) : cache.Increment(windowKey, by, 2 * Window);

    void AssertFits(int cost)
    {
        if (cost > Limit)
            throw new ArgumentOutOfRangeException(nameof(cost), $"An attempt costing [{cost}] can never fit in the limit [{Limit}] of rate limiter [{GetType().FullName}]");
    }

    (string Current, string Previous) WindowKeys(string key, double now)
    {
        var start = WindowStart(now);
        return ($"{key}-{Milliseconds(start)}", $"{key}-{Milliseconds(start - Window.TotalSeconds)}");
    }

    double WindowStart(double now) => Math.Floor(now / Window.TotalSeconds) * Window.TotalSeconds;

    // Sliding window approximation: the previous window weighs the share of it the sliding window still covers
    double Estimate(long current, long previous, double now) => previous * (1 - ElapsedShare(now)) + current;

    double ElapsedShare(double now) => (now - WindowStart(now)) / Window.TotalSeconds;

    double RetryAfter(long current, long previous, double now, int cost)
    {
        var window = Window.TotalSeconds;
        var elapsedShare = ElapsedShare(now);

        // Fits in this window once the previous one weighs little enough
        if (current + cost <= Limit)
            return (1 - (double)(Limit - current - cost) / previous - elapsedShare) * window;

        // Otherwise in the next one, where the current window becomes the previous
        return (1 - elapsedShare) * window + Math.Max(0, 1 - (double)(Limit - cost) / current) * window;
    }

    RateLimit ToRateLimit(bool allowed, int remaining, double retryAfter, double now) =>
        new(allowed, Name, Limit, Window, remaining, TimeSpan.FromSeconds(retryAfter), TimeSpan.FromSeconds((1 - ElapsedShare(now)) * Window.TotalSeconds));

    static string Milliseconds(double seconds) => ((long)Math.Round(seconds * 1000)).ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex WordStart();
}
