using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Web;

public abstract class WebApi
{
    public virtual void Routes(Router router) { }

    public virtual Route? ClaimRoute(Request request) => null;

    public virtual Task<Response?> Handle(Request request) => Task.FromResult<Response?>(null);

    public virtual bool UseCommonMiddlewares() => false;
}
