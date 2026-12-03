namespace Cube.Queues;

public sealed class RetryLater(TimeSpan? delay = null) : Exception($"The item asked to be retried in {(delay ?? TimeSpan.Zero).TotalSeconds} seconds")
{
    public TimeSpan Delay { get; } = delay ?? TimeSpan.Zero;
}
