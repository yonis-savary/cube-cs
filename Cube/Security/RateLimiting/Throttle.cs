using Cube.Web;
using Cube.Web.Http;

namespace Cube.Security.RateLimiting;

public sealed class Throttle<TLimiter>(TLimiter limiter) : IRouteMiddleware where TLimiter : RequestRateLimiter
{
    public async Task<Response> Handle(Request request, Func<Request, Task<Response>> next)
    {
        var rateLimit = await limiter.AttemptRequestAsync(request);
        if (!rateLimit.Allowed)
            return Response.TooManyRequests("Too many requests").WithHeaders(rateLimit.ToHeaders());

        return (await next(request)).WithHeaders(rateLimit.ToHeaders());
    }
}
