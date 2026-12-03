using Cube.Web.Http;

namespace Cube.Security.RateLimiting;

public abstract class RequestRateLimiter : RateLimiter
{
    public RateLimit AttemptRequest(Request request, int cost = 1) => Attempt(KeyOf(request), cost);

    public Task<RateLimit> AttemptRequestAsync(Request request, int cost = 1) => AttemptAsync(KeyOf(request), cost);

    // A request without a client address shares one counter with every other
    protected virtual string KeyOf(Request request) => request.GetClientIp() ?? "no-address";
}
