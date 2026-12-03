namespace Cube.Web.Routing;

public sealed class RouteGroup : IRouteElement
{
    readonly List<IRouteElement> elements = [];
    readonly Route matcher;

    public RouteGroup(string prefix = "/", IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null)
    {
        Prefix = Route.JoinPaths(prefix);
        Middlewares = RouterCallStack.AssertMiddlewares(middlewares ?? []);
        Extras = extras ?? new Dictionary<string, object?>();
        matcher = new Route(Route.JoinPaths(Prefix, "{any:any}"), static () => { });
    }

    public string Prefix { get; }

    public IReadOnlyList<Type> Middlewares { get; }

    public IReadOnlyDictionary<string, object?> Extras { get; }

    public IEnumerable<Route> Routes => ((IRouteElement)this).GetRoutes();

    public RouteGroup MergeWith(RouteGroup group)
    {
        var extras = new Dictionary<string, object?>(Extras);
        foreach (var (name, value) in group.Extras)
            extras[name] = value;

        return new RouteGroup(Route.JoinPaths(Prefix, group.Prefix), [.. Middlewares, .. group.Middlewares], extras);
    }

    public bool Matches(string path) => path == Prefix || matcher.MatchPath(path) is not null;

    public void AddRoutes(params IEnumerable<Route> routes)
    {
        foreach (var route in routes)
        {
            route.ApplyGroup(Prefix, Middlewares, Extras);
            elements.Add(route);
        }
    }

    public RouteGroup AddSubGroup(RouteGroup group)
    {
        var added = MergeWith(group);
        elements.Add(added);
        return added;
    }

    public RouteMatch? FindMatchingRoute(string method, string path, List<string> allowedMethods) =>
        ((IRouteElement)this).FindMatchingRoute(method, path, allowedMethods);

    IEnumerable<Route> IRouteElement.GetRoutes() => elements.SelectMany(element => element.GetRoutes());

    RouteMatch? IRouteElement.FindMatchingRoute(string method, string path, List<string> allowedMethods)
    {
        foreach (var element in elements)
        {
            if (element is RouteGroup group && !group.Matches(path))
                continue;

            if (element.FindMatchingRoute(method, path, allowedMethods) is { } match)
                return match;
        }

        return null;
    }
}
