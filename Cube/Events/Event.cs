namespace Cube.Events;

public abstract class Event
{
    public virtual string Name => GetType().FullName!;

    public bool IsPrevented { get; private set; }

    public Event Prevent()
    {
        IsPrevented = true;
        return this;
    }

    public bool Dispatch(EventDispatcher? dispatcher = null)
    {
        dispatcher ??= EventDispatcher.Instance;
        return dispatcher.Dispatch(this);
    }
}
