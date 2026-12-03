using System.Text.Json.Nodes;
using Cube.Web.Http;

namespace Cube.Web.OpenApi.Attributes;

public abstract class ResponseAttribute : Attribute
{
    public int Status { get; init; } = StatusCode.Ok;

    public string? Description { get; init; }

    public string MimeType { get; init; } = "application/json";

    internal abstract JsonObject Describe(SchemaBuilder schemas);

    private protected JsonObject WithContent(JsonObject content) =>
        new() { ["description"] = Description ?? "", ["content"] = new JsonObject { [MimeType] = content } };
}
