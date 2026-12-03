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
