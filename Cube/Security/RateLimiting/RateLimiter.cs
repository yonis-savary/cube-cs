using System.Globalization;
using System.Text.RegularExpressions;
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

    public RateLimit Attempt(string key, int cost = 1)
    {
        AssertFits(cost);
        var now = Now();
        var (currentKey, previousKey) = WindowKeys(key, now);
        var cache = GetCache();

        var current = cache.Increment(currentKey, cost, 2 * Window);
        var previous = CountOf(previousKey);
        var estimated = Estimate(current, previous, now);
        if (estimated <= Limit)
            return ToRateLimit(true, (int)Math.Floor(Limit - estimated), 0, now);

        current = cache.Increment(currentKey, -cost, 2 * Window);
        var remaining = Math.Max(0, (int)Math.Floor(Limit - Estimate(current, previous, now)));
        return ToRateLimit(false, remaining, RetryAfter(current, previous, now, cost), now);
    }

    public async Task<RateLimit> Wait(string key, int cost = 1, TimeSpan? timeout = null)
    {
        var deadline = timeout is { } duration ? Now() + duration.TotalSeconds : double.PositiveInfinity;
        while (true)
        {
            var rateLimit = Attempt(key, cost);
            if (rateLimit.Allowed)
                return rateLimit;
            if (Now() + rateLimit.RetryAfter.TotalSeconds > deadline)
                throw new RateLimitTimeoutException($"Rate limiter [{GetType().FullName}] has no room for [{key}] before the {timeout!.Value.TotalSeconds}s timeout");

            await Sleep(rateLimit.RetryAfter);
        }
    }

    public TimeSpan AvailableIn(string key, int cost = 1)
    {
        AssertFits(cost);
        var now = Now();
        var (currentKey, previousKey) = WindowKeys(key, now);
        var current = CountOf(currentKey);
        var previous = CountOf(previousKey);

        return Estimate(current, previous, now) + cost <= Limit
            ? TimeSpan.Zero
            : TimeSpan.FromSeconds(RetryAfter(current, previous, now, cost));
    }

    public void Clear(string key)
    {
        var (currentKey, previousKey) = WindowKeys(key, Now());
        GetCache().Delete(currentKey);
        GetCache().Delete(previousKey);
    }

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

    long CountOf(string windowKey) => GetCache().Increment(windowKey, 0, 2 * Window);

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
