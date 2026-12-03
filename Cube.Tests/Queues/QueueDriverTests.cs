using Cube.Data.Sql;
using Cube.Queues;
using Cube.Queues.Drivers;
using Cube.Tests.Data;

namespace Cube.Tests.Queues;

public sealed class QueueDriverTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    public static TheoryData<string> Drivers => ["memory", DatabaseDrivers.Sqlite, DatabaseDrivers.MySql, DatabaseDrivers.Postgres, "redis"];

    readonly string queue = $"test-queue-{Guid.NewGuid():N}";

    internal static IQueueDriver Create(string driver, TestDatabases databases)
    {
        if (driver == "redis" && !TestDatabases.ServicesEnabled)
            Assert.Skip("The redis service is off: run `make test` to start it");

        return driver switch
        {
            "memory" => new MemoryQueueDriver(),
            "redis" => new RedisQueueDriver("127.0.0.1", int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_REDIS_PORT") ?? "9913")),
            _ => new DatabaseQueueDriver(database: databases.Get(driver)),
        };
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public void GivesTheDueItemsInOrder(string driver)
    {
        var queueDriver = Create(driver, databases);
        queueDriver.Push(queue, QueuedItem.Now("first"));
        queueDriver.Push(queue, QueuedItem.Now("second"));
        queueDriver.Push(queue, QueuedItem.In(TimeSpan.FromHours(1), "later"));
        queueDriver.Push($"{queue}-other", QueuedItem.Now("elsewhere"));

        Assert.Equal("first", queueDriver.Next(queue)!.Payload);
        Assert.Equal("second", queueDriver.Next(queue)!.Payload);
        Assert.Null(queueDriver.Next(queue));
        Assert.Equal("elsewhere", queueDriver.Next($"{queue}-other")!.Payload);
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public void ADelayedItemComesOnceDue(string driver)
    {
        var queueDriver = Create(driver, databases);
        Assert.Null(queueDriver.Next(queue));                   // connects first: a connection opened by Push() could outlast the delay
        var item = new QueuedItem("retry", 3, DateTimeOffset.UtcNow.AddMilliseconds(-5));
        queueDriver.Push(queue, item with { AvailableAt = DateTimeOffset.UtcNow.AddMilliseconds(300) });

        Assert.Null(queueDriver.Next(queue));
        Thread.Sleep(400);

        var next = queueDriver.Next(queue)!;
        Assert.Equal(("retry", 3), (next.Payload, next.Attempt));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public void FlushEmptiesOneQueue(string driver)
    {
        var queueDriver = Create(driver, databases);
        queueDriver.Push(queue, QueuedItem.Now("first"));
        queueDriver.Push(queue, QueuedItem.In(TimeSpan.FromHours(1), "later"));
        queueDriver.Push($"{queue}-other", QueuedItem.Now("kept"));

        queueDriver.Flush(queue);

        Assert.Null(queueDriver.Next(queue));
        Assert.NotNull(queueDriver.Next($"{queue}-other"));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public async Task ConcurrentWorkersNeverShareAnItem(string driver)
    {
        var queueDriver = Create(driver, databases);
        foreach (var index in Enumerable.Range(0, 20))
            queueDriver.Push(queue, QueuedItem.Now($"item-{index}"));

        var workers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var taken = new List<string>();
            for (var tries = 0; tries < 200 && queueDriver.Next(queue) is var item; tries++)
            {
                if (item is not null)
                    taken.Add(item.Payload);
            }

            return taken;
        }, TestContext.Current.CancellationToken));

        var taken = (await Task.WhenAll(workers)).SelectMany(items => items).ToArray();

        Assert.Equal(20, taken.Length);
        Assert.Equal(20, taken.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public async Task PushesAndTakesItemsAsynchronously(string driver)
    {
        var queueDriver = Create(driver, databases);
        Assert.Null(await queueDriver.NextAsync(queue));

        await queueDriver.PushAsync(queue, QueuedItem.Now("first"));
        await queueDriver.PushAsync(queue, QueuedItem.In(TimeSpan.FromHours(1), "later"));
        await queueDriver.PushAsync(queue, QueuedItem.Now("second"));

        Assert.Equal("first", (await queueDriver.NextAsync(queue))?.Payload);
        Assert.Equal("second", (await queueDriver.NextAsync(queue))?.Payload);
        Assert.Null(await queueDriver.NextAsync(queue));

        await queueDriver.FlushAsync(queue);
        await queueDriver.PushAsync(queue, QueuedItem.In(TimeSpan.FromMilliseconds(-5), "due"));
        Assert.Equal("due", (await queueDriver.NextAsync(queue))?.Payload);
    }

    [Fact]
    public void ADatabaseDriverCreatesItsTableInEachAmbientDatabase()
    {
        var driver = new DatabaseQueueDriver();
        using var first = new Database();
        using var second = new Database();

        Database.WithInstance(first, () => driver.Push("mails", QueuedItem.Now("first")));
        Database.WithInstance(second, () => driver.Push("mails", QueuedItem.Now("second")));

        Assert.Equal("first", Database.WithInstance(first, () => driver.Next("mails"))?.Payload);
        Assert.Equal("second", Database.WithInstance(second, () => driver.Next("mails"))?.Payload);
    }

    [Fact]
    public void ARedisDriverNeedsAHost()
    {
        var environment = new Cube.Env.AppEnvironment();
        environment.Set("QUEUE_REDIS_HOST", "");

        Assert.Throws<ArgumentException>(() => Cube.Env.AppEnvironment.WithInstance(environment, () => new RedisQueueDriver()));
    }
}
