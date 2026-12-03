using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class ObjectResponseAttribute(Type type) : ResponseAttribute
{
    public Type Type { get; } = type;

    internal override JsonObject Describe(SchemaBuilder schemas) => WithContent(new JsonObject { ["schema"] = schemas.FromType(Type) });
}
