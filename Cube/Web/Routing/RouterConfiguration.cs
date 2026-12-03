using Cube.Env.Configuration;

namespace Cube.Web.Routing;

public sealed class RouterConfiguration(
    bool loadControllers = true,
    IEnumerable<WebApi>? apis = null,
    IEnumerable<Type>? commonMiddlewares = null,
    string commonPrefix = "/",
    IReadOnlyDictionary<string, string>? securityHeaders = null) : ConfigurationElement<RouterConfiguration>
{
    public bool LoadControllers { get; } = loadControllers;

    public IReadOnlyList<WebApi> Apis { get; } = [.. apis ?? []];

    public IReadOnlyList<Type> CommonMiddlewares { get; } = RouterCallStack.AssertMiddlewares(commonMiddlewares ?? []);

    public string CommonPrefix { get; } = commonPrefix;

    public IReadOnlyDictionary<string, string> SecurityHeaders { get; } = securityHeaders ?? new Dictionary<string, string>();
}
