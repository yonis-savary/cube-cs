using Cube.Core;
using Cube.Web.Http;

namespace Cube.Web.Routing;

public sealed class RouterCallStack(Func<Request, Task<Response>> handler, IReadOnlyList<Type> middlewares, Injector? injector = null)
{
    readonly Injector injector = injector ?? Injector.Instance;

    public static IReadOnlyList<Type> AssertMiddlewares(IEnumerable<Type> middlewares)
    {
        var checkedTypes = middlewares.ToArray();
        var invalid = checkedTypes.FirstOrDefault(type => !type.IsClass || type.IsAbstract || !typeof(IRouteMiddleware).IsAssignableFrom(type));
        if (invalid is not null)
            throw new ArgumentException($"[{invalid.FullName}] is not a middleware: expected a concrete class implementing [{typeof(IRouteMiddleware).FullName}]");

        return checkedTypes;
    }

    public Task<Response> Invoke(Request request) => Next(0, request);

    Task<Response> Next(int index, Request request)
    {
        if (index >= middlewares.Count)
            return handler(request);

        var middleware = (IRouteMiddleware)injector.Instanciate(middlewares[index]);
        return middleware.Handle(request, next => Next(index + 1, next));
    }
}
