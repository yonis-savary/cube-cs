using Cube.Env.Configuration;
using Cube.Queues;

namespace Cube.Web.Runners;

public sealed class WebProcessRunnersConfiguration(IEnumerable<Type>? queues = null, bool scheduler = false, IReadOnlyDictionary<Type, int>? concurrency = null)
    : ConfigurationElement<WebProcessRunnersConfiguration>
{
    public IReadOnlyList<Type> Queues { get; } = [.. (queues ?? []).Select(AssertIsQueue)];

    public bool Scheduler { get; } = scheduler;

    public IReadOnlyDictionary<Type, int> Concurrency { get; } = AssertConcurrency(concurrency ?? new Dictionary<Type, int>(), queues ?? []);

    public int ConcurrencyOf(Type queue) => Concurrency.GetValueOrDefault(queue, 1);

    static Type AssertIsQueue(Type type) => typeof(JobQueue).IsAssignableFrom(type) && !type.IsAbstract
        ? type
        : throw new ArgumentException($"[{type.FullName}] cannot run in the web process: a queue is a concrete class extending JobQueue");

    static IReadOnlyDictionary<Type, int> AssertConcurrency(IReadOnlyDictionary<Type, int> concurrency, IEnumerable<Type> queues)
    {
        var running = queues.ToHashSet();
        foreach (var (queue, workers) in concurrency)
        {
            if (!running.Contains(queue))
                throw new ArgumentException($"[{queue.FullName}] has a concurrency but is not among the queues of the web process");
            if (workers < 1)
                throw new ArgumentOutOfRangeException(nameof(concurrency), workers, $"The concurrency of [{queue.FullName}] must be at least 1");
        }

        return concurrency;
    }
}
