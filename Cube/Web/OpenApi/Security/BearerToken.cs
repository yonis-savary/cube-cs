using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Security;

public sealed class BearerToken(string format = "JWT", string componentName = "BearerAuth") : IOpenApiSecurityScheme
{
    public string Format { get; } = format;

    public string ComponentName { get; } = componentName;

    public JsonObject ToSchema() => new() { ["type"] = "http", ["scheme"] = "bearer", ["bearerFormat"] = Format };
}
