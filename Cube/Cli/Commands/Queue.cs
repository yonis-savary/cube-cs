using System.Runtime.InteropServices;
using Cube.Core;
using Cube.Queues;

namespace Cube.Cli.Commands;

public sealed class Queue : Command
{
    public override string Description => "Run a queue until it is stopped, or flush it (cube:queue -q SendInvoices [--flush])";

    public override string Manual => """
        cube:queue -q <queue> [--flush]

        Process the items of a queue until SIGTERM or Ctrl+C, the current item being finished first

        -q, --queue  The queue class: its full name, or its name alone when no other queue shares it
        -f, --flush  Delete every item of the queue instead
        """;

    public override int Execute(Args args)
    {
        if (args.GetValue("q", "queue") is not { } target)
            return Abort("Give the queue to run with -q or --queue");

        var candidates = Autoloader.ClassesThatExtends<JobQueue>()
            .Where(type => !type.IsAbstract && (type.FullName == target || type.Name == target || type.FullName!.EndsWith($".{target}", StringComparison.Ordinal)))
            .ToArray();

        if (candidates is not [var queueType])
            return Abort(candidates.Length == 0
                ? $"Could not find a queue class named [{target}]"
                : $"[{target}] matches several queue classes, give one of them: {string.Join(", ", candidates.Select(type => type.FullName))}");

        var queue = (JobQueue)Injector.Instance.Instanciate(queueType);
        if (args.Has("f", "flush"))
        {
            queue.Flush();
            Terminal.Print($"Flushed {queue.Name}");
            return 0;
        }

        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
        {
            signal.Cancel = true;
            queue.Stop();
        });
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, signal =>
        {
            signal.Cancel = true;
            queue.Stop();
        });

        queue.Loop().GetAwaiter().GetResult();
        return 0;
    }
}
