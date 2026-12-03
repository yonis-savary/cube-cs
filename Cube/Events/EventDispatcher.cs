using Cube.Core;

namespace Cube.Events;

[Shared]
public sealed class EventDispatcher : Component<EventDispatcher>, IHasDefaultInstance<EventDispatcher>
{
    readonly Dictionary<string, List<Action<Event>>> subscriptions = [];
    readonly Lock subscriptionsLock = new();

    public static EventDispatcher GetDefaultInstance() => WithDiscoveredListeners();

    public static EventDispatcher WithDiscoveredListeners(Injector? injector = null)
    {
        injector ??= Injector.Instance;
        var dispatcher = new EventDispatcher();
        foreach (var listenerType in Autoloader.ClassesThatExtends<EventListener>())
            ((EventListener)injector.Instanciate(listenerType)).Register(dispatcher);

        return dispatcher;
    }

    public EventDispatcher On<TEvent>(Action<TEvent> callback) where TEvent : Event =>
        On(typeof(TEvent).FullName!, dispatched => callback((TEvent)dispatched));

    public EventDispatcher On(string eventName, Action<Event> callback)
    {
        lock (subscriptionsLock)
        {
            if (!subscriptions.TryGetValue(eventName, out var callbacks))
                subscriptions[eventName] = callbacks = [];

            callbacks.Add(callback);
        }

        return this;
    }

    public bool Dispatch(string eventName) => Dispatch(new CustomEvent(eventName));

    public bool Dispatch(Event dispatched)
    {
        foreach (var callback in CallbacksOf(dispatched.Name))
        {
            callback(dispatched);
            if (!dispatched.IsPrevented)
                continue;

            if (dispatched is not PreventedEvent)
                Dispatch(new PreventedEvent(dispatched));
            return false;
        }

        return true;
    }

    Action<Event>[] CallbacksOf(string eventName)
    {
        lock (subscriptionsLock)
            return subscriptions.TryGetValue(eventName, out var callbacks) ? [.. callbacks] : [];
    }
}
