using Cube.Env.Configuration;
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
    public async Task TheLoopRunsUntilStopped()
    {
        var queue = new SendInvoices(driver);
        var loop = queue.Loop(TestContext.Current.CancellationToken);
        queue.Push(Ada);
        queue.Push(Ada with { InvoiceId = 2 });

        for (var wait = 0; wait < 100 && queue.Handled.Count < 2; wait++)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        queue.Stop();
        await loop;

        Assert.Equal([1L, 2L], queue.Handled.Select(handled => handled.Item.InvoiceId));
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

    [Fact]
    public async Task TheLoopSurvivesAFailureOfTheDriver()
    {
        var (logger, provider) = ListLoggerProvider.CreateLogger();
        var queue = new SendInvoices(new FailingOnceQueueDriver(driver));
        queue.Push(Ada);
        var configuration = new Configuration(new QueueConfiguration(failureDelay: TimeSpan.FromMilliseconds(10)));

        var loop = Configuration.WithInstance(configuration, () => queue.Loop(TestContext.Current.CancellationToken, logger));
        for (var wait = 0; wait < 100 && queue.Handled.Count < 1; wait++)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        queue.Stop();
        await loop;

        Assert.Equal([(Ada, 1)], queue.Handled);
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
    [InlineData("Unknown", "Could not find a queue class named [Unknown]")]
    [InlineData(null, "Give the queue to run with -q or --queue")]
    public void TheCommandNeedsAQueue(string? target, string error)
    {
        var (status, _, errors) = target is null ? CommandLineTests.Run("cube:queue") : CommandLineTests.Run("cube:queue", "-q", target);

        Assert.Equal(1, status);
        Assert.Contains(error, errors);
    }
}
