using Cube.Env.Configuration;
using Cube.Queues.Drivers;

namespace Cube.Queues;

public sealed class QueueConfiguration(IQueueDriver? driver = null, TimeSpan? idleDelay = null, TimeSpan? failureDelay = null) : ConfigurationElement<QueueConfiguration>
{
    public IQueueDriver Driver { get; } = driver ?? MemoryQueueDriver.Instance;

    public TimeSpan IdleDelay { get; } = idleDelay ?? TimeSpan.FromMilliseconds(50);

    public TimeSpan FailureDelay { get; } = failureDelay ?? TimeSpan.FromSeconds(5);
}
