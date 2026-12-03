namespace Cube.Web.Routing;

interface IRouteElement
{
    IEnumerable<Route> GetRoutes();

    RouteMatch? FindMatchingRoute(string method, string path, List<string> allowedMethods);
}
