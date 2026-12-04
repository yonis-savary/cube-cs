using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class ResourceResponseAttribute(Type resource) : ResponseAttribute
{
    public Type Resource { get; } = resource;

    public bool IsArray { get; init; }

    public string[] With { get; init; } = [];

    public string? Key { get; init; }

    public string? Json { get; init; }

    internal override JsonObject Describe(SchemaBuilder schemas)
    {
        var (resourceSchema, resourceExample) = schemas.Resource(Resource, With);
        JsonObject schema = IsArray ? SchemaBuilder.ArrayOf(resourceSchema) : resourceSchema;
        JsonNode? example = IsArray ? new JsonArray(resourceExample) : resourceExample;

        if (Key is null)
        {
            return Json is null
                ? WithContent(new JsonObject { ["schema"] = schema, ["example"] = example })
                : throw new InvalidOperationException($"The [{Resource.Name}] response has a Json but no Key to place the resource in");
        }

        var siblings = Json is null ? [] : JsonNode.Parse(Json) as JsonObject
            ?? throw new InvalidOperationException($"The Json of the [{Resource.Name}] response must be an object, got {Json}");
        if (siblings.ContainsKey(Key))
            throw new InvalidOperationException($"The Json of the [{Resource.Name}] response already holds the key [{Key}] the resource goes in");

        var properties = new JsonObject { [Key] = schema };
        var wrappedExample = new JsonObject { [Key] = example };
        foreach (var (name, value) in siblings)
        {
            properties[name] = schemas.FromData(value);
            wrappedExample[name] = value?.DeepClone();
        }

        var wrapped = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. properties.Select(property => (JsonNode?)property.Key)]),
        };
        return WithContent(new JsonObject { ["schema"] = wrapped, ["example"] = wrappedExample });
    }
}
