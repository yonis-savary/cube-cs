using System.Text.Json.Nodes;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class ResourceResponseAttribute(Type resource) : JsonExampleResponseAttribute
{
    public Type Resource { get; } = resource;

    public bool IsArray { get; init; }

    public string[] With { get; init; } = [];

    public string? Key { get; init; }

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

        var wrapped = schemas.FromExample(siblings, DeclaredKeys, $"The [{Resource.Name}] response", "its Json");
        var properties = wrapped["properties"]!.AsObject();
        properties.Insert(0, Key, schema);
        wrapped["required"] = new JsonArray([.. properties.Where(property => !OptionalKeys.Contains(property.Key)).Select(property => (JsonNode?)property.Key)]);

        var wrappedExample = new JsonObject { [Key] = example };
        foreach (var (name, value) in siblings)
            wrappedExample[name] = value?.DeepClone();

        return WithContent(new JsonObject { ["schema"] = wrapped, ["example"] = wrappedExample });
    }

    internal static JsonObject DescribeTogether(IReadOnlyList<ResourceResponseAttribute> responses, SchemaBuilder schemas)
    {
        var unkeyed = responses.FirstOrDefault(response => response.Key is null);
        if (unkeyed is not null)
            throw new InvalidOperationException($"The [{unkeyed.Resource.Name}] response shares the status {unkeyed.Status} with other resources, but has no Key to place it in");

        var properties = new JsonObject();
        var required = new JsonArray();
        var example = new JsonObject();
        foreach (var response in responses)
        {
            var content = response.Describe(schemas)["content"]![response.MimeType]!;
            foreach (var (name, schema) in content["schema"]!["properties"]!.AsObject())
            {
                if (properties.ContainsKey(name))
                    throw new InvalidOperationException($"Two responses of status {response.Status} describe the key [{name}], the second in the [{response.Resource.Name}] one");

                properties[name] = schema!.DeepClone();
                example[name] = content["example"]![name]?.DeepClone();
            }

            foreach (var key in content["schema"]!["required"]!.AsArray())
                required.Add(key!.DeepClone());
        }

        var schemaTogether = new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required };
        return responses[0].WithContent(new JsonObject { ["schema"] = schemaTogether, ["example"] = example });
    }
}
