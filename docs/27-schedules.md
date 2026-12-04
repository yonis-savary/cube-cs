[← Encryption](./26-encryption.md) · [Contents](./README.md) · [Queues →](./28-queues.md)

# Schedules

A class extending `Schedule` declares tasks, and is discovered like a controller:

```csharp
public sealed class ReportSchedule : Schedule
{
    public override void Tasks(Scheduler scheduler) => scheduler
        .Add("0 7 * * 1-5", Reports.SendDaily)                       // a static method
        .Add(CronExpression.EveryHour(2), Inventory.Refresh)         // or an instance method, built by the Injector
        .Add("*/5 * * * *", Imports.Run, locked: false);             // may overlap its previous run
}
```

A task is a public method of a class, whose parameters are injected; a lambda is refused, since
`routine:run` finds the task by its name. Run `routine:launch` every minute from the crontab
(`routine:generate` prints the line): it starts each due task in its own process, through
`routine:run <class> <method>`. A locked task is skipped while its previous run still holds its lock
file, in `Storage/Scheduler`.

`CronExpression` reads five fields (minute, hour, day of the month, month, day of the week), each
`*`, a value, a list `1,15`, a range `9-17` or a step `*/5`. Sunday is `0` or `7`, and when both
day fields are given a day matching either is enough, as crontab does. Times are those of the
application timezone, see [Dates and timezone](./16-models.md#dates-and-timezone).

[← Encryption](./26-encryption.md) · [Contents](./README.md) · [Queues →](./28-queues.md)
