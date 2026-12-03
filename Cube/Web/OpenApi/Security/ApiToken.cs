using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Security;

public sealed class ApiToken(string headerName = "X-API-Token", string componentName = "ApiTokenAuth") : IOpenApiSecurityScheme
{
    public string HeaderName { get; } = headerName;

    public string ComponentName { get; } = componentName;

    public JsonObject ToSchema() => new() { ["type"] = "apiKey", ["in"] = "header", ["name"] = HeaderName };
}
