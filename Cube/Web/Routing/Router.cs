using Cube.Core;
using Cube.Core.Exceptions;
using Cube.Web.Http;

namespace Cube.Web.Routing;

[Shared]
public sealed class Router : Component<Router>
{
    readonly RouterConfiguration configuration;
    readonly Injector injector;
    readonly RouteGroup root;
    readonly List<WebApi> apis;
    readonly Dictionary<string, string> defaultHeaders;
    readonly Lock loadLock = new();
    RouteGroup currentGroup;
    volatile bool routesAreLoaded;
    bool routesAreLoading;

    public Router(RouterConfiguration configuration, Injector? injector = null)
    {
        this.configuration = configuration;
        this.injector = injector ?? Injector.Instance;
        root = new RouteGroup(configuration.CommonPrefix, configuration.CommonMiddlewares);
        currentGroup = root;
        apis = [.. configuration.Apis];
        defaultHeaders = new Dictionary<string, string>(configuration.SecurityHeaders, StringComparer.OrdinalIgnoreCase)
        {
            ["X-Content-Type-Options"] = "nosniff",
        };
    }

    public RouteGroup Root => root;

    public IEnumerable<Route> Routes
    {
        get
        {
            LoadRoutes();
            return root.Routes;
        }
    }

    public IReadOnlyList<WebApi> Apis => apis;

    public void LoadRoutes()
    {
        if (routesAreLoaded)
            return;

        lock (loadLock)
        {
            // A controller reading the routes while they load gets those declared so far, instead of loading them again
            if (routesAreLoaded || routesAreLoading)
                return;
            routesAreLoading = true;

            // Marked loaded once done only: a request outside the lock must not see a half-built table and answer 404
            try
            {
                if (configuration.LoadControllers)
                    LoadControllers();

                foreach (var api in apis)
                    api.Routes(this);
            }
            finally
            {
                routesAreLoading = false;
                routesAreLoaded = true;
            }
        }
    }

    public void LoadControllers()
    {
        foreach (var controllerType in Autoloader.ClassesThatExtends<Controller>())
            ((Controller)injector.Instanciate(controllerType)).Routes(this);
    }

    public void AddApi(WebApi api)
    {
        api.Routes(this);
        apis.Add(api);
    }

    public void AddRoutes(params IEnumerable<Route?> routes) =>
        currentGroup.AddRoutes(routes.OfType<Route>());

    public void Group(
        string prefix = "/",
        IEnumerable<Type>? middlewares = null,
        IReadOnlyDictionary<string, object?>? extras = null,
        IEnumerable<Route?>? routes = null,
        Action<Router>? function = null)
    {
        var parentGroup = currentGroup;
        currentGroup = currentGroup.AddSubGroup(new RouteGroup(prefix, middlewares, extras));
        try
        {
            function?.Invoke(this);
            AddRoutes(routes ?? []);
        }
        finally
        {
            currentGroup = parentGroup;
        }
    }

    public async Task<Response> Route(Request request)
    {
        var response = await ResolveResponse(request);
        return response
            .WithRequestedRange(request)
            .WithDefaultCorsHeaders(request)
            .WithDefaultHeaders(defaultHeaders);
    }

    async Task<Response> ResolveResponse(Request request)
    {
        LoadRoutes();

        foreach (var api in apis)
        {
            if (await AskApi(api, request) is { } claimed)
                return claimed;
        }

        var allowedMethods = new List<string>();
        if (root.FindMatchingRoute(request.Method, request.Path, allowedMethods) is { } match)
        {
            request.SlugValues = match.SlugValues;
            return await CallRoute(match.Route, request);
        }

        var allowed = allowedMethods.Distinct().ToArray();
        if (allowed.Length == 0)
            return new Response(StatusCode.NotFound);
        if (request.Method == "OPTIONS")
            return Response.NoContent()
                .WithCorsHeaders(request, allowed)
                .WithHeaders(new Dictionary<string, string> { ["Allow"] = string.Join(", ", allowed.Append("OPTIONS").Distinct()) });

        return Response.Text($"Forbidden method, got {request.Method} method, only {string.Join(", ", allowed)} are allowed", StatusCode.MethodNotAllowed)
            .WithHeaders(new Dictionary<string, string> { ["Allow"] = string.Join(", ", allowed) });
    }

    async Task<Response?> AskApi(WebApi api, Request request)
    {
        try
        {
            if (api.ClaimRoute(request) is { } route)
            {
                request.SlugValues = route.MatchPath(request.Path) ?? new Dictionary<string, string>();
                await request.LoadBodyAsync(configuration.MaxBodySize);
                return await WithCommonMiddlewares(claimed => route.Invoke(claimed, injector), request);
            }

            if (!api.UseCommonMiddlewares())
                return await api.Handle(request);

            var declined = false;
            var response = await WithCommonMiddlewares(async passed =>
            {
                if (await api.Handle(passed) is { } handled)
                    return handled;

                declined = true;
                return new Response(StatusCode.NotFound);
            }, request);
            return declined ? null : response;
        }
        catch (ResponseException exception)
        {
            return exception.Response;
        }
    }

    Task<Response> WithCommonMiddlewares(Func<Request, Task<Response>> handler, Request request) =>
        new RouterCallStack(handler, root.Middlewares, injector).Invoke(request);

    async Task<Response> CallRoute(Route route, Request request)
    {
        try
        {
            await request.LoadBodyAsync(configuration.MaxBodySize);
            return await route.Invoke(request, injector);
        }
        catch (ResponseException exception)
        {
            return exception.Response;
        }
    }
}
