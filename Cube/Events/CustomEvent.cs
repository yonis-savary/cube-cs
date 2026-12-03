namespace Cube.Events;

public sealed class CustomEvent(string name, object? data = null) : Event
{
    public override string Name { get; } = name;

    public object? Data { get; } = data;
}
