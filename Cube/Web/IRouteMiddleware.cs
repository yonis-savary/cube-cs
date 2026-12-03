using Cube.Web.Http;

namespace Cube.Web;

public interface IRouteMiddleware
{
    Task<Response> Handle(Request request, Func<Request, Task<Response>> next);
}
