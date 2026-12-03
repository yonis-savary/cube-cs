using Cube.Data.Models;
using Cube.Events;

namespace Cube.Security.Events;

public sealed class AuthenticatedUser(Model user, object? userId) : Event
{
    public Model User { get; } = user;

    public object? UserId { get; } = userId;
}
