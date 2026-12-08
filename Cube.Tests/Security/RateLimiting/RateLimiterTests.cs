using Cube.Env.Caches;
using Cube.Security.RateLimiting;
using Cube.Tests.Env.Caches;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Security.RateLimiting;

public sealed class LoginRateLimiter : RequestRateLimiter
{
    readonly Cache cache = TestCaches.Memory();

    protected override int Limit => 3;

    protected override TimeSpan Window => TimeSpan.FromMinutes(1);

    public double CurrentTime { get; set; } = 1_000_000;

    public List<TimeSpan> Sleeps { get; } = [];

    protected override Cache GetCache() => cache;

    protected override double Now() => CurrentTime;

    protected override Task Sleep(TimeSpan duration)
    {
        Sleeps.Add(duration);
        CurrentTime += duration.TotalSeconds;
        return Task.CompletedTask;
    }
}

public sealed class ThrottledLoginRateLimiter : RequestRateLimiter
{
    static readonly Cache SharedCache = TestCaches.Memory();

    protected override int Limit => 3;

    protected override TimeSpan Window => TimeSpan.FromMinutes(1);

    protected override Cache GetCache() => SharedCache;
}

public sealed class RateLimiterTests
{
    // A multiple of the 60 seconds window: every test starts 20 seconds into a window
    const double WindowStart = 1_000_020;

    [Fact]
    public void AllowsUpToTheLimitInAWindow()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };

        var attempts = Enumerable.Range(0, 4).Select(_ => limiter.Attempt("ada")).ToList();

        Assert.Equal([true, true, true, false], attempts.Select(attempt => attempt.Allowed));
        Assert.Equal([2, 1, 0, 0], attempts.Select(attempt => attempt.Remaining));
        Assert.True(limiter.Attempt("bob").Allowed);
        Assert.Equal("login-rate-limiter", attempts[0].Policy);
    }

    [Fact]
    public void ThePreviousWindowWeighsWhatTheSlidingWindowStillCovers()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        for (var attempt = 0; attempt < 3; attempt++)
            limiter.Attempt("ada");

        limiter.CurrentTime = WindowStart + 60 + 30;

        Assert.True(limiter.Attempt("ada").Allowed);
        var refused = limiter.Attempt("ada");
        Assert.False(refused.Allowed);
        Assert.Equal(TimeSpan.Zero, limiter.AvailableIn("bob"));

        limiter.CurrentTime += refused.RetryAfter.TotalSeconds + 0.01;
        Assert.True(limiter.Attempt("ada").Allowed);
    }

    [Fact]
    public void ARefusedAttemptTellsWhenToRetry()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        for (var attempt = 0; attempt < 3; attempt++)
            limiter.Attempt("ada");

        var refused = limiter.Attempt("ada");

        Assert.Equal(refused.RetryAfter, limiter.AvailableIn("ada"));
        limiter.CurrentTime += refused.RetryAfter.TotalSeconds + 0.01;
        Assert.True(limiter.Attempt("ada").Allowed);
    }

    [Fact]
    public async Task WaitSleepsUntilThereIsRoom()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        for (var attempt = 0; attempt < 3; attempt++)
            limiter.Attempt("ada");

        var rateLimit = await limiter.Wait("ada");

        Assert.True(rateLimit.Allowed);
        Assert.NotEmpty(limiter.Sleeps);
        await Assert.ThrowsAsync<RateLimitTimeoutException>(() => limiter.Wait("ada", timeout: TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task TheAsyncApiCountsInTheSameWindows()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };

        var attempts = new List<RateLimit>();
        for (var attempt = 0; attempt < 4; attempt++)
            attempts.Add(await limiter.AttemptAsync("ada"));

        Assert.Equal([true, true, true, false], attempts.Select(attempt => attempt.Allowed));
        Assert.False(limiter.Attempt("ada").Allowed);
        Assert.Equal(limiter.AvailableIn("ada"), await limiter.AvailableInAsync("ada"));
        Assert.NotEqual(TimeSpan.Zero, await limiter.AvailableInAsync("ada"));

        await limiter.ClearAsync("ada");
        Assert.Equal(TimeSpan.Zero, await limiter.AvailableInAsync("ada"));
        Assert.True((await limiter.AttemptRequestAsync(new Request("GET", "/", ip: "10.0.0.1"))).Allowed);
    }

    [Fact]
    public void AnIpv6ClientIsCountedByItsSlash64()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        foreach (var ip in new[] { "2001:db8:1:2::1", "2001:db8:1:2::2", "2001:db8:1:2:ffff:ffff:ffff:ffff" })
            Assert.True(limiter.AttemptRequest(new Request("GET", "/", ip: ip)).Allowed);

        Assert.False(limiter.AttemptRequest(new Request("GET", "/", ip: "2001:db8:1:2::3")).Allowed);
        Assert.True(limiter.AttemptRequest(new Request("GET", "/", ip: "2001:db8:1:3::1")).Allowed);
        Assert.NotEqual(TimeSpan.Zero, limiter.AvailableIn("2001:db8:1:2::/64"));
    }

    [Fact]
    public void AnIpv4ClientIsCountedByItsAddress()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        for (var attempt = 0; attempt < 3; attempt++)
            limiter.AttemptRequest(new Request("GET", "/", ip: "203.0.113.7"));

        Assert.False(limiter.AttemptRequest(new Request("GET", "/", ip: "203.0.113.7")).Allowed);
        Assert.True(limiter.AttemptRequest(new Request("GET", "/", ip: "203.0.113.8")).Allowed);
    }

    [Fact]
    public void ClearForgetsTheAttempts()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        for (var attempt = 0; attempt < 3; attempt++)
            limiter.Attempt("ada");

        limiter.Clear("ada");

        Assert.True(limiter.Attempt("ada").Allowed);
    }

    [Fact]
    public void RefusesACostThatCanNeverFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoginRateLimiter().Attempt("ada", 4));
    }

    [Fact]
    public void DescribesItselfInHeaders()
    {
        var limiter = new LoginRateLimiter { CurrentTime = WindowStart + 20 };
        var allowed = limiter.Attempt("ada");
        limiter.Attempt("ada");
        limiter.Attempt("ada");
        var refused = limiter.Attempt("ada");

        Assert.Equal("\"login-rate-limiter\";q=3;w=60", allowed.ToHeaders()["RateLimit-Policy"]);
        Assert.Equal("\"login-rate-limiter\";r=2;t=40", allowed.ToHeaders()["RateLimit"]);
        Assert.False(allowed.ToHeaders().ContainsKey("Retry-After"));
        Assert.Equal(((long)Math.Ceiling(refused.RetryAfter.TotalSeconds)).ToString(), refused.ToHeaders()["Retry-After"]);
    }

    [Fact]
    public async Task ThrottleAnswers429OnceTheLimitIsReached()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Post("/login", (Request request) => Response.Ok("welcome"), [typeof(Throttle<ThrottledLoginRateLimiter>)]));

        var responses = new List<Response>();
        for (var attempt = 0; attempt < 4; attempt++)
            responses.Add(await router.Route(new Request("POST", "/login", ip: "203.0.113.7")));

        Assert.Equal([StatusCode.Ok, StatusCode.Ok, StatusCode.Ok, StatusCode.TooManyRequests], responses.Select(response => response.Status));
        Assert.StartsWith("\"throttled-login-rate-limiter\";r=0;t=", responses[2].GetHeader("RateLimit"));
        Assert.NotNull(responses[3].GetHeader("Retry-After"));
    }
}
