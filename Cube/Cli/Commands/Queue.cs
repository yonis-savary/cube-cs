using System.Runtime.InteropServices;
using Cube.Core;
using Cube.Queues;

namespace Cube.Cli.Commands;

public sealed class Queue : Command
{
    public override string Description => "Run a queue until it is stopped, or flush it (cube:queue -q SendInvoices [--concurrency 4] [--flush])";

    public override string Manual => """
        cube:queue -q <queue> [--concurrency <n>] [--flush]

        Process the items of a queue until SIGTERM or Ctrl+C, the items in flight being finished first

        -q, --queue        The queue class: its full name, or its name alone when no other queue shares it
        -c, --concurrency  How many items are processed at once, 1 by default
        -f, --flush        Delete every item of the queue instead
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

        var concurrencyValue = args.GetValue("c", "concurrency", "1");
        if (!int.TryParse(concurrencyValue, out var concurrency) || concurrency < 1)
            return Abort($"The concurrency must be a positive number of items, got [{concurrencyValue}]");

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

        queue.Loop(concurrency: concurrency).GetAwaiter().GetResult();
        return 0;
    }
}
