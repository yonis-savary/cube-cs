using Cube.Events;

namespace Cube.Security.Events;

public sealed class FailedAuthentication(string identifier) : Event
{
    public string Identifier { get; } = identifier;
}
