using System.Text.Json.Nodes;
using Cube.Web.Http;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class NoContentResponseAttribute : ResponseAttribute
{
    public NoContentResponseAttribute(string? description = null)
    {
        Status = StatusCode.NoContent;
        Description = description;
    }

    internal override JsonObject Describe(SchemaBuilder schemas) => new() { ["description"] = Description ?? "No content" };
}
