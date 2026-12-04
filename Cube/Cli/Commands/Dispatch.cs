using Cube.Core;
using Cube.Events;

namespace Cube.Cli.Commands;

public sealed class Dispatch(EventDispatcher dispatcher, Injector injector) : Command
{
    public override string Description => "Dispatch an event by its class name or its end, e.g. cube:dispatch -e PostDeployment";

    public override string Manual => """
        cube:dispatch -e|--event <class>

        <class>  The full name of an Event class, or its end: App.Events.PostDeployment, Events.PostDeployment, PostDeployment
        """;

    public override int Execute(Args args)
    {
        if (args.GetValue("e", "event") is not { } name)
            return Abort("An event class name is needed (-e|--event)");

        var candidates = Autoloader.ClassesThatExtends<Event>()
            .Where(type => !type.IsAbstract && (type.FullName == name || type.FullName!.EndsWith($".{name}", StringComparison.Ordinal)))
            .ToArray();

        if (candidates is not [var eventType])
            return Abort(candidates.Length == 0
                ? $"No Event class found for [{name}]"
                : $"[{name}] matches several Event classes, give one of them: {string.Join(", ", candidates.Select(type => type.FullName))}", 2);

        dispatcher.Dispatch((Event)injector.Instanciate(eventType));
        return 0;
    }
}
