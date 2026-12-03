namespace Cube.Queues;

public interface IQueueDriver
{
    void Push(string queue, QueuedItem item);

    QueuedItem? Next(string queue);

    void Flush(string queue);
}
