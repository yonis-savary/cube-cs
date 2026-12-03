namespace Cube.Queues;

public interface IQueueDriver
{
    void Push(string queue, QueuedItem item);

    QueuedItem? Next(string queue);

    void Flush(string queue);

    // A driver doing no I/O keeps these defaults; a networked one answers them asynchronously
    Task PushAsync(string queue, QueuedItem item)
    {
        Push(queue, item);
        return Task.CompletedTask;
    }

    Task<QueuedItem?> NextAsync(string queue) => Task.FromResult(Next(queue));

    Task FlushAsync(string queue)
    {
        Flush(queue);
        return Task.CompletedTask;
    }
}
