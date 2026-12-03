using Cube.Routines;

namespace Cube.Cli.Commands.Routine;

public sealed class Launch : Command
{
    public override string Scope => "routine";

    public override string Description => "Run the scheduled tasks due now, each in its own process (meant to run every minute, see routine:generate)";

    public override int Execute(Args args)
    {
        Scheduler.Instance.Launch().GetAwaiter().GetResult();
        return 0;
    }
}
