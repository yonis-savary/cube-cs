using Cube.Core;
using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;
using Cube.Env.Configuration;
using Cube.Queues;
using Cube.Queues.Drivers;
using Cube.Routines;
using Cube.Tests.Queues;
using Cube.Web;
using Cube.Web.Runners;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cube.Tests.Web.Runners;

public sealed class WebProcessRunnersTests
{
    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void OnlyAQueueCanRunInTheWebProcess()
    {
        var exception = Assert.Throws<ArgumentException>(() => new WebProcessRunnersConfiguration(queues: [typeof(Scheduler)]));

        Assert.Contains("[Cube.Routines.Scheduler] cannot run in the web process", exception.Message);
    }

    [Fact]
    public async Task TheServerRunsNothingButRequestsByDefault()
    {
        await using var application = Server.Build(["--urls", "http://127.0.0.1:0"]);

        Assert.DoesNotContain(application.Services.GetServices<IHostedService>(), service => service is QueueRunner or SchedulerRunner);
    }

    [Fact]
    public async Task TheServerRunsTheConfiguredQueuesAndScheduler()
    {
        await using var application = Server.Build(["--urls", "http://127.0.0.1:0"], new WebProcessRunnersConfiguration([typeof(ArchiveOrders)], scheduler: true));
        var services = application.Services.GetServices<IHostedService>().ToArray();

        Assert.IsType<ArchiveOrders>(Assert.Single(services.OfType<QueueRunner>()).Queue);
        Assert.Single(services.OfType<SchedulerRunner>());
    }

    [Fact]
    public async Task AQueueRunnerProcessesItemsUntilTheServerStops()
    {
        using var scope = Scope.Begin();
        var journal = Scope.Current.Provide(new QueueJournal());
        journal.Gate.SetResult();
        var driver = new MemoryQueueDriver();
        var configuration = new Configuration(new QueueConfiguration(driver, idleDelay: TimeSpan.FromMilliseconds(5)));

        await Configuration.WithInstanceAsync(configuration, async () =>
        {
            var queue = new JournaledInvoices(journal, new ItemContext());
            var runner = new QueueRunner(queue, concurrency: 2);
            await runner.StartAsync(Cancellation);

            queue.Push(new InvoiceToSend(1, "ada@shop.test"));
            for (var wait = 0; wait < 100 && journal.Entries.Count == 0; wait++)
                await Task.Delay(20, Cancellation);
            await runner.StopAsync(Cancellation);
            return true;
        });

        Assert.Single(journal.Entries);
    }

    [Fact]
    public void AQueueRunsWithItsConfiguredConcurrency()
    {
        var runners = new WebProcessRunnersConfiguration([typeof(ArchiveOrders), typeof(SendInvoices)], concurrency: new Dictionary<Type, int> { [typeof(ArchiveOrders)] = 3 });

        Assert.Equal((3, 1), (runners.ConcurrencyOf(typeof(ArchiveOrders)), runners.ConcurrencyOf(typeof(SendInvoices))));
        Assert.Throws<ArgumentException>(() => new WebProcessRunnersConfiguration([typeof(SendInvoices)], concurrency: new Dictionary<Type, int> { [typeof(ArchiveOrders)] = 3 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WebProcessRunnersConfiguration([typeof(ArchiveOrders)], concurrency: new Dictionary<Type, int> { [typeof(ArchiveOrders)] = 0 }));
    }

    [Fact]
    public async Task TheServerGivesEachQueueRunnerItsConcurrency()
    {
        await using var application = Server.Build(["--urls", "http://127.0.0.1:0"], new WebProcessRunnersConfiguration([typeof(ArchiveOrders)], concurrency: new Dictionary<Type, int> { [typeof(ArchiveOrders)] = 4 }));

        Assert.Equal(4, Assert.Single(application.Services.GetServices<IHostedService>().OfType<QueueRunner>()).Concurrency);
    }

    [Fact]
    public async Task OnlyTheFirstInstanceLaunchesAMinute()
    {
        var cache = new Cache(new MemoryCacheDriver());
        var launched = new List<string>();
        Task<int> Record(ScheduledTask task)
        {
            lock (launched)
                launched.Add(task.Name);
            return Task.FromResult(0);
        }
        var minute = new DateTimeOffset(2026, 12, 3, 7, 0, 0, TimeSpan.Zero);

        var first = await new SchedulerRunner(new Scheduler(), cache, Record).LaunchOnce(minute);
        var second = await new SchedulerRunner(new Scheduler(), cache, Record).LaunchOnce(minute);
        var next = await new SchedulerRunner(new Scheduler(), cache, Record).LaunchOnce(minute.AddMinutes(1));

        Assert.True(first);
        Assert.False(second);
        Assert.True(next);
        Assert.Single(launched, "Cube.Tests.Routines.ReportMailer::SendDaily");
    }
}
