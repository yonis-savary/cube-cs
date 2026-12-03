namespace Cube.Events;

public abstract class EventListener
{
    public abstract void Register(EventDispatcher events);
}
