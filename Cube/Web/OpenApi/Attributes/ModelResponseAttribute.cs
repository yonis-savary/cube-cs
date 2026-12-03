using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class ModelResponseAttribute(Type model) : ResponseAttribute
{
    public Type Model { get; } = model;

    public bool IsArray { get; init; }

    public string[] With { get; init; } = [];

    internal override JsonObject Describe(SchemaBuilder schemas)
    {
        var schema = schemas.LoadedModel(Model, With);
        return WithContent(new JsonObject { ["schema"] = IsArray ? SchemaBuilder.ArrayOf(schema) : schema });
    }
}
