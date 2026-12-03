using Cube.Env.Logging;
using Cube.Routines;
using Microsoft.Extensions.Logging;

namespace Cube.Cli.Commands.Routine;

public sealed class Run : Command
{
    public override string Scope => "routine";

    public override string Description => "Run one scheduled task, skipped while its previous run holds the lock (routine:launch calls it)";

    public override string Manual => """
        routine:run <class> <method> [--without-lock]

        <class> <method>  App.Reports SendWeekly
        --without-lock    Run even while a previous run of the task is still running
        """;

    public override int Execute(Args args)
    {
        if (args.GetValues() is not [var className, var methodName, ..])
            return Abort("Give the task to run, for example: routine:run App.Reports SendWeekly");

        try
        {
            Scheduler.Instance.Run(Scheduler.FindTask(className, methodName), !args.Has(null, "without-lock")).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception exception)
        {
            Logger.Instance.LogError(exception, "Task {Class}::{Method} failed", className, methodName);
            return 1;
        }
    }
}
