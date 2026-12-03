using Cube.Security;
using Cube.Web;
using Cube.Web.Http;

namespace Cube.IntegrationApp.Http;

public sealed class MustBeLogged : IRouteMiddleware
{
    public Task<Response> Handle(Request request, Func<Request, Task<Response>> next) =>
        Authentication.Instance.IsLogged()
            ? next(request)
            : Task.FromResult(Response.Unauthorized("Login first"));
}
