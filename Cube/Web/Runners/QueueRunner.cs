using Cube.Core;
using Cube.Env.Logging;
using Cube.Queues;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cube.Web.Runners;

public sealed class QueueRunner(JobQueue queue, Logger? logger = null, int concurrency = 1) : BackgroundService
{
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    public JobQueue Queue { get; } = queue;

    public int Concurrency { get; } = concurrency;

    // The web process must outlive its workers: a driver failure, Redis being down, is logged and the loop starts again
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        await Task.Yield();
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await Scope.RunAsync(() => Queue.Loop(stopping, concurrency: Concurrency));
            }
            catch (Exception exception) when (!stopping.IsCancellationRequested)
            {
                (logger ?? Logger.Instance).LogError(exception, "Queue {Queue} failed in the web process, restarting in {Delay}", Queue.Name, RetryDelay);
                await Task.Delay(RetryDelay, stopping);
            }
        }
    }
}
