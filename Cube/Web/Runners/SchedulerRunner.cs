using Cube.Core;
using Cube.Data;
using Cube.Env.Caches;
using Cube.Env.Logging;
using Cube.Routines;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cube.Web.Runners;

public sealed class SchedulerRunner(
    Scheduler? scheduler = null,
    Cache? cache = null,
    Func<ScheduledTask, Task<int>>? taskRunner = null,
    Logger? logger = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        await Task.Yield();
        while (!stopping.IsCancellationRequested)
        {
            var now = DateTimeConfiguration.Resolve().Now();
            var nextMinute = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Offset).AddMinutes(1);
            try
            {
                await Task.Delay(nextMinute - now, stopping);
                await LaunchOnce(nextMinute);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                (logger ?? Logger.Instance).LogError(exception, "The scheduler failed to launch the tasks of {Minute}", nextMinute);
            }
        }
    }

    // Every web instance wakes up each minute: the first to claim the minute in the shared cache launches it
    public async Task<bool> LaunchOnce(DateTimeOffset minute)
    {
        var claims = await (cache ?? Cache.Instance).IncrementAsync($"scheduler:{minute.UtcDateTime:yyyyMMddHHmm}", 1, TimeSpan.FromMinutes(5));
        if (claims != 1)
            return false;

        await Scope.RunAsync(() => (scheduler ?? Scheduler.Instance).Launch(minute.DateTime, taskRunner, logger));
        return true;
    }
}
