using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;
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
        var queue = new SendInvoices(new MemoryQueueDriver());
        var runner = new QueueRunner(queue);
        await runner.StartAsync(Cancellation);

        queue.Push(new InvoiceToSend(1, "ada@shop.test"));
        for (var wait = 0; wait < 100 && queue.Handled.Count == 0; wait++)
            await Task.Delay(20, Cancellation);
        await runner.StopAsync(Cancellation);

        Assert.Single(queue.Handled);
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
