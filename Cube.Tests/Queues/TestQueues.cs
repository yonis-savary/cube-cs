using Cube.Queues;

namespace Cube.Tests.Queues;

public sealed record InvoiceToSend(long InvoiceId, string Email);

public sealed class SendInvoices(IQueueDriver driver) : JobQueue<InvoiceToSend>
{
    public List<(InvoiceToSend Item, int Attempt)> Handled { get; } = [];

    public Func<InvoiceToSend, int, Exception?> Failure { get; set; } = (_, _) => null;

    public Func<Exception, TimeSpan?> RetryPolicy { get; set; } = _ => null;

    protected override IQueueDriver GetDriver() => driver;

    public override Task Handle(InvoiceToSend item)
    {
        if (Failure(item, Attempt) is { } failure)
            throw failure;

        Handled.Add((item, Attempt));
        return Task.CompletedTask;
    }

    protected override TimeSpan? OnError(Exception exception, InvoiceToSend item) => RetryPolicy(exception);
}

public sealed class ArchiveOrders : JobQueue<long>
{
    public override Task Handle(long orderId) => Task.CompletedTask;
}

public sealed class FailingOnceQueueDriver(IQueueDriver inner) : IQueueDriver
{
    int calls;

    public void Push(string queue, QueuedItem item) => inner.Push(queue, item);

    public QueuedItem? Next(string queue) =>
        Interlocked.Increment(ref calls) == 1 ? throw new InvalidOperationException("Redis is down") : inner.Next(queue);

    public void Flush(string queue) => inner.Flush(queue);
}
