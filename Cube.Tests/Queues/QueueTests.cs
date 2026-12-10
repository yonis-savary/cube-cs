using Cube.Core;
using Cube.Env.Configuration;
using Cube.Env.Logging;
using Cube.Queues;
using Cube.Queues.Drivers;
using Cube.Tests.Cli;
using Cube.Tests.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Tests.Queues;

public sealed class QueueTests
{
    static readonly InvoiceToSend Ada = new(1, "ada@shop.test");

    readonly MemoryQueueDriver driver = new();

    [Fact]
    public async Task AnItemGoesThroughItsJsonPayload()
    {
        var queue = new SendInvoices(driver);
        queue.Push(Ada);

        Assert.True(await queue.ProcessNext());
        Assert.False(await queue.ProcessNext());
        Assert.Equal([(Ada, 1)], queue.Handled);
    }

    [Fact]
    public async Task AnItemPushedAsynchronouslyIsProcessed()
    {
        var queue = new SendInvoices(driver);
        await queue.PushAsync(Ada);
        await queue.PushInAsync(TimeSpan.FromHours(1), Ada);

        Assert.True(await queue.ProcessNext());
        Assert.False(await queue.ProcessNext());

        await queue.FlushAsync();
        Assert.Null(driver.Next(queue.Name));
        Assert.Equal([(Ada, 1)], queue.Handled);
    }

    [Fact]
    public async Task AnItemPushedLaterWaitsItsDelay()
    {
        var queue = new SendInvoices(driver);
        queue.PushIn(TimeSpan.FromHours(1), Ada);

        Assert.False(await queue.ProcessNext());
        Assert.Empty(queue.Handled);
    }

    [Fact]
    public async Task RetryLaterPushesTheItemBackWithTheNextAttempt()
    {
        var queue = new SendInvoices(driver) { Failure = (_, attempt) => attempt == 1 ? new RetryLater() : null };
        queue.Push(Ada);

        Assert.False(await queue.ProcessNext());
        Assert.True(await queue.ProcessNext());
        Assert.Equal([(Ada, 2)], queue.Handled);
    }

    [Fact]
    public async Task AFailedItemIsDroppedUnlessOnErrorAsksForARetry()
    {
        var dropped = new SendInvoices(driver) { Failure = (_, _) => new InvalidOperationException("SMTP is down") };
        dropped.Push(Ada);
        Assert.False(await dropped.ProcessNext());
        Assert.False(await dropped.ProcessNext());

        var retried = new SendInvoices(new MemoryQueueDriver())
        {
            Failure = (_, attempt) => attempt < 3 ? new InvalidOperationException("SMTP is down") : null,
            RetryPolicy = _ => TimeSpan.Zero,
        };
        retried.Push(Ada);
        for (var run = 0; run < 3; run++)
            await retried.ProcessNext();

        Assert.Equal([(Ada, 3)], retried.Handled);
    }

    [Fact]
    public async Task AnItemThatNoLongerDeserializesIsDroppedWithoutLoggingItsPayload()
    {
        var (logger, provider) = ListLoggerProvider.CreateLogger();
        var queue = new SendInvoices(driver);
        driver.Push(queue.Name, QueuedItem.Now("""{"InvoiceId":"secret-invoice"}"""));
        queue.Push(Ada);

        Assert.False(await queue.ProcessNext(logger));
        Assert.True(await queue.ProcessNext(logger));

        Assert.Equal([(Ada, 1)], queue.Handled);
        var dropped = Assert.Single(provider.Lines, line => line.Level == LogLevel.Error);
        Assert.Contains("Cube.Tests.Queues.SendInvoices", dropped.Message);
        Assert.DoesNotContain("secret-invoice", dropped.Message);
    }

    const string QueueName = "Cube.Tests.Queues.JournaledInvoices";

    static async Task WaitFor(Func<bool> condition)
    {
        for (var wait = 0; wait < 250 && !condition(); wait++)
            await Task.Delay(20, TestContext.Current.CancellationToken);
    }

    async Task<QueueJournal> RunLoop(Func<JournaledInvoices, QueueJournal, Task> scenario, IQueueDriver? loopDriver = null, int concurrency = 1, Logger? logger = null)
    {
        using var scope = Scope.Begin();
        var journal = Scope.Current.Provide(new QueueJournal());
        var configuration = new Configuration(new QueueConfiguration(loopDriver ?? driver, idleDelay: TimeSpan.FromMilliseconds(5), failureDelay: TimeSpan.FromMilliseconds(10)));

        await Configuration.WithInstanceAsync(configuration, async () =>
        {
            var queue = new JournaledInvoices(journal, new ItemContext());
            var loop = queue.Loop(TestContext.Current.CancellationToken, logger, concurrency);
            await scenario(queue, journal);
            queue.Stop();
            await loop;
            return true;
        });

        return journal;
    }

    [Fact]
    public async Task TheLoopRunsUntilStopped()
    {
        var recorded = await RunLoop(async (queue, journal) =>
        {
            journal.Gate.SetResult();
            queue.Push(Ada);
            queue.Push(Ada with { InvoiceId = 2 });
            await WaitFor(() => journal.Entries.Count == 2);
        });

        Assert.Equal([1L, 2L], recorded.Entries.Select(entry => entry.InvoiceId));
    }

    [Fact]
    public async Task EachItemGetsItsOwnQueueAndScope()
    {
        var recorded = await RunLoop(async (queue, journal) =>
        {
            journal.Gate.SetResult();
            queue.Push(Ada);
            queue.Push(Ada with { InvoiceId = 2, Email = "retry" });
            await WaitFor(() => journal.Entries.Count == 3);
        });

        Assert.Equal([(1L, 1), (2L, 1), (2L, 2)], recorded.Entries.Select(entry => (entry.InvoiceId, entry.Attempt)));
        Assert.Equal(3, recorded.Entries.Select(entry => entry.Queue).Distinct().Count());
        Assert.Equal(3, recorded.Entries.Select(entry => entry.Context).Distinct().Count());
    }

    [Fact]
    public async Task ConcurrentWorkersProcessSeveralItemsAtOnceAndFinishThemOnStop()
    {
        var recorded = await RunLoop(async (queue, journal) =>
        {
            for (var invoice = 1; invoice <= 5; invoice++)
                queue.Push(Ada with { InvoiceId = invoice });

            await WaitFor(() => journal.MostInFlight == 3);
            queue.Stop();
            journal.Gate.SetResult();
        }, concurrency: 3);

        Assert.Equal(3, recorded.MostInFlight);
        Assert.Equal([1L, 2L, 3L], recorded.Entries.Select(entry => entry.InvoiceId).Order());
        Assert.NotNull(driver.Next(QueueName));
        Assert.NotNull(driver.Next(QueueName));
        Assert.Null(driver.Next(QueueName));
    }

    [Fact]
    public async Task ALoopNeedsAtLeastOneWorker() =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new ArchiveOrders().Loop(TestContext.Current.CancellationToken, concurrency: 0));

    [Fact]
    public async Task TheLoopSurvivesAFailureOfTheDriver()
    {
        var (logger, provider) = ListLoggerProvider.CreateLogger();

        var recorded = await RunLoop(async (queue, journal) =>
        {
            journal.Gate.SetResult();
            queue.Push(Ada);
            await WaitFor(() => journal.Entries.Count == 1);
        }, new FailingOnceQueueDriver(driver), logger: logger);

        Assert.Equal([1L], recorded.Entries.Select(entry => entry.InvoiceId));
        Assert.Contains(provider.Lines, line => line.Level == LogLevel.Error && line.Exception is InvalidOperationException);
    }

    [Fact]
    public void TheQueueIsNamedAfterItsClass() =>
        Assert.Equal("Cube.Tests.Queues.ArchiveOrders", new ArchiveOrders().Name);

    [Fact]
    public void TheCommandFlushesAQueueFoundByItsName()
    {
        new ArchiveOrders().Push(42);

        var (status, output, _) = CommandLineTests.Run("cube:queue", "-q", "ArchiveOrders", "--flush");

        Assert.Equal((0, "Flushed Cube.Tests.Queues.ArchiveOrders\n"), (status, output));
        Assert.Null(MemoryQueueDriver.Instance.Next("Cube.Tests.Queues.ArchiveOrders"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("many")]
    public void TheCommandNeedsAPositiveConcurrency(string concurrency)
    {
        var (status, _, errors) = CommandLineTests.Run("cube:queue", "-q", "ArchiveOrders", "--concurrency", concurrency);

        Assert.Equal(1, status);
        Assert.Contains($"The concurrency must be a positive number of items, got [{concurrency}]", errors);
    }

    [Theory]
    [InlineData("Unknown", "Could not find a queue class named [Unknown]")]
    [InlineData(null, "Give the queue to run with -q or --queue")]
    public void TheCommandNeedsAQueue(string? target, string error)
    {
        var (status, _, errors) = target is null ? CommandLineTests.Run("cube:queue") : CommandLineTests.Run("cube:queue", "-q", target);

        Assert.Equal(1, status);
        Assert.Contains(error, errors);
    }
}
