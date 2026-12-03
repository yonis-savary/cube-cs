using Cube.Web.Routing;

namespace Cube.Web;

public abstract class Controller : WebApi
{
    public abstract override void Routes(Router router);
}
