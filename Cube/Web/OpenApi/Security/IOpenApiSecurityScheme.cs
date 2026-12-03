using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Security;

public interface IOpenApiSecurityScheme
{
    string ComponentName { get; }

    JsonObject ToSchema();
}
