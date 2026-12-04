using Cube.Events;
using Cube.Web.Routing;

namespace Cube.Web.Events;

public sealed class SocketServerSetup(Router router) : Event
{
    public Router Router { get; } = router;
}
