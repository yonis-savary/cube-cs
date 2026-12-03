using System.Globalization;

namespace Cube.Security.RateLimiting;

public sealed record RateLimit(bool Allowed, string Policy, int Limit, TimeSpan Window, int Remaining, TimeSpan RetryAfter, TimeSpan ResetsIn)
{
    public IReadOnlyDictionary<string, string> ToHeaders()
    {
        var waitSeconds = Seconds(Allowed ? ResetsIn : RetryAfter);
        var headers = new Dictionary<string, string>
        {
            ["RateLimit-Policy"] = $"\"{Policy}\";q={Limit};w={Seconds(Window)}",
            ["RateLimit"] = $"\"{Policy}\";r={Remaining};t={waitSeconds}",
        };

        if (!Allowed)
            headers["Retry-After"] = Seconds(RetryAfter);

        return headers;
    }

    static string Seconds(TimeSpan duration) => ((long)Math.Ceiling(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
}
