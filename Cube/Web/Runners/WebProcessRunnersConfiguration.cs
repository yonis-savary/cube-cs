using Cube.Env.Configuration;
using Cube.Queues;

namespace Cube.Web.Runners;

public sealed class WebProcessRunnersConfiguration(IEnumerable<Type>? queues = null, bool scheduler = false)
    : ConfigurationElement<WebProcessRunnersConfiguration>
{
    public IReadOnlyList<Type> Queues { get; } = [.. (queues ?? []).Select(AssertIsQueue)];

    public bool Scheduler { get; } = scheduler;

    static Type AssertIsQueue(Type type) => typeof(JobQueue).IsAssignableFrom(type) && !type.IsAbstract
        ? type
        : throw new ArgumentException($"[{type.FullName}] cannot run in the web process: a queue is a concrete class extending JobQueue");
}
