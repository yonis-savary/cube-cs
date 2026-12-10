using System.Runtime.CompilerServices;
using Cube.Core;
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

public sealed record JournalEntry(long InvoiceId, int Attempt, int Queue, int Context);

public sealed class QueueJournal : Component<QueueJournal>
{
    readonly Lock entriesLock = new();
    readonly List<JournalEntry> entries = [];
    int inFlight;

    public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int MostInFlight { get; private set; }

    public IReadOnlyList<JournalEntry> Entries
    {
        get
        {
            lock (entriesLock)
                return [.. entries];
        }
    }

    public void Enter()
    {
        lock (entriesLock)
            MostInFlight = Math.Max(MostInFlight, ++inFlight);
    }

    public void Leave(JournalEntry entry)
    {
        lock (entriesLock)
        {
            inFlight--;
            entries.Add(entry);
        }
    }
}

public sealed class ItemContext : Component<ItemContext>;

public sealed class JournaledInvoices(QueueJournal journal, ItemContext context) : JobQueue<InvoiceToSend>
{
    public override async Task Handle(InvoiceToSend item)
    {
        journal.Enter();
        await journal.Gate.Task;
        if (item.Email == "retry" && Attempt == 1)
        {
            journal.Leave(new JournalEntry(item.InvoiceId, Attempt, RuntimeHelpers.GetHashCode(this), RuntimeHelpers.GetHashCode(context)));
            throw new RetryLater(TimeSpan.Zero);
        }

        journal.Leave(new JournalEntry(item.InvoiceId, Attempt, RuntimeHelpers.GetHashCode(this), RuntimeHelpers.GetHashCode(context)));
    }
}
