namespace Cube.Security.RateLimiting;

public sealed class RateLimitTimeoutException(string message) : TimeoutException(message);
