namespace Cube.Web.Routing;

public sealed record RouteMatch(Route Route, IReadOnlyDictionary<string, string> SlugValues);
