using Cube.Core;

namespace Cube.Queues.Drivers;

[Shared]
public sealed class MemoryQueueDriver : Component<MemoryQueueDriver>, IQueueDriver
{
    readonly Dictionary<string, List<QueuedItem>> queues = [];
    readonly Lock queuesLock = new();

    public void Push(string queue, QueuedItem item)
    {
        lock (queuesLock)
        {
            if (!queues.TryGetValue(queue, out var items))
                queues[queue] = items = [];

            items.Add(item);
        }
    }

    public QueuedItem? Next(string queue)
    {
        lock (queuesLock)
        {
            if (!queues.TryGetValue(queue, out var items))
                return null;

            var due = items.Where(item => item.IsDue()).MinBy(item => item.AvailableAt);
            if (due is not null)
                items.Remove(due);

            return due;
        }
    }

    public void Flush(string queue)
    {
        lock (queuesLock)
            queues.Remove(queue);
    }
}
