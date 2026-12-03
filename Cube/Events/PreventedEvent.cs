namespace Cube.Events;

public sealed class PreventedEvent(Event prevented) : Event
{
    public Event Prevented { get; } = prevented;
}
