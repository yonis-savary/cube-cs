using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class ResourceResponseAttribute(Type resource) : ResponseAttribute
{
    public Type Resource { get; } = resource;

    public bool IsArray { get; init; }

    public string[] With { get; init; } = [];

    internal override JsonObject Describe(SchemaBuilder schemas)
    {
        var (schema, example) = schemas.Resource(Resource, With);
        return IsArray
            ? WithContent(new JsonObject { ["schema"] = SchemaBuilder.ArrayOf(schema), ["example"] = new JsonArray(example) })
            : WithContent(new JsonObject { ["schema"] = schema, ["example"] = example });
    }
}
