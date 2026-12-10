using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Cube.Core;
using Cube.Data.Models;
using Cube.Data.Models.Relations;
using Cube.Data.Sql;
using Cube.Web.Http.Rules;
using Cube.Web.OpenApi.Attributes;
using Cube.Web.Routing;

namespace Cube.Web.OpenApi;

internal sealed partial class SchemaBuilder
{
    public const string ValidationErrors = "ValidationErrors";

    readonly List<Type> usedModels = [];
    readonly Dictionary<string, JsonObject> sharedSchemas = [];
    readonly NullabilityInfoContext nullability = new();
    readonly HashSet<Type> typesInProgress = [];

    public static JsonObject ArrayOf(JsonNode items) => new() { ["type"] = "array", ["items"] = items };

    public static JsonObject RefTo(string schemaName) => new() { ["$ref"] = $"#/components/schemas/{schemaName}" };

    public JsonObject ModelRef(Type modelType)
    {
        if (!usedModels.Contains(modelType))
            usedModels.Add(modelType);

        return RefTo(modelType.Name);
    }

    public JsonObject SharedRef(string name, JsonObject schema)
    {
        sharedSchemas.TryAdd(name, schema);
        return RefTo(name);
    }

    public JsonObject ValidationErrorsRef() => SharedRef(ValidationErrors, new JsonObject
    {
        ["anyOf"] = new JsonArray(
            ArrayOf(new JsonObject { ["type"] = "string" }),
            new JsonObject { ["type"] = "object", ["additionalProperties"] = RefTo(ValidationErrors) }),
    });

    public JsonObject ToComponentSchemas()
    {
        var schemas = new JsonObject();
        foreach (var (name, schema) in sharedSchemas)
            schemas[name] = schema.DeepClone();

        // A model schema can reference models not seen yet: the list grows while it is read
        for (var index = 0; index < usedModels.Count; index++)
            schemas[usedModels[index].Name] = ModelSchema(usedModels[index]);

        return schemas;
    }

    public JsonObject FromRule(Rule rule)
    {
        var schema = rule switch
        {
            ObjectParam objectRule => FromObjectRule(objectRule),
            ArrayParam arrayRule => ArrayOf(FromRule(arrayRule.ChildRule)),
            AnyKeyObjectParam anyKeyRule => new JsonObject { ["type"] = "object", ["additionalProperties"] = FromRule(anyKeyRule.ValueRule) },
            _ => FromValueRule(rule),
        };

        return rule.IsNullable ? Nullable(schema) : schema;
    }

    public static JsonObject FromSlugType(string slugType) => slugType switch
    {
        "int" => new JsonObject { ["type"] = "integer" },
        "float" => new JsonObject { ["type"] = "number", ["format"] = "float" },
        "any" => [],
        "date" => new JsonObject { ["type"] = "string", ["format"] = "date" },
        "uuid" => new JsonObject { ["type"] = "string", ["format"] = "uuid" },
        "time" or "datetime" or "hex" => new JsonObject { ["type"] = "string", ["pattern"] = Route.SlugFormats[slugType] },
        _ => new JsonObject { ["type"] = "string", ["pattern"] = slugType },
    };

    public JsonObject ModelKey(Type modelType)
    {
        var prototype = Model.Instanciate(modelType);
        return prototype.GetPrimaryKey() is { } primaryKey && prototype.GetFields().TryGetValue(primaryKey, out var field)
            ? FromRule(field.ToRule(false))
            : [];
    }

    public JsonObject FromType(Type type) => FromType(type, isNullable: false);

    public JsonObject FromType(ParameterInfo parameter) => FromType(parameter.ParameterType, nullability.Create(parameter).ReadState == NullabilityState.Nullable);

    public JsonObject FromType(Type type, bool isNullable)
    {
        if (System.Nullable.GetUnderlyingType(type) is { } underlying)
            return Nullable(FromType(underlying, false));

        var schema = FromNonNullableType(type);
        return isNullable ? Nullable(schema) : schema;
    }

    public JsonObject FromData(JsonNode? data) => data switch
    {
        JsonObject values => new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(values.Select(value => KeyValuePair.Create(value.Key, (JsonNode?)FromData(value.Value)))),
        },
        JsonArray { Count: 0 } => new JsonObject { ["type"] = "array" },
        JsonArray values => ArrayOf(FromData(values[0])),
        JsonValue value => value.GetValueKind() switch
        {
            JsonValueKind.String when Rfc3339DateTime().IsMatch(value.GetValue<string>()) => new JsonObject { ["type"] = "string", ["format"] = "date-time" },
            JsonValueKind.String => new JsonObject { ["type"] = "string" },
            JsonValueKind.True or JsonValueKind.False => new JsonObject { ["type"] = "boolean" },
            JsonValueKind.Number when value.TryGetValue<long>(out _) => new JsonObject { ["type"] = "integer" },
            JsonValueKind.Number => new JsonObject { ["type"] = "number", ["format"] = "float" },
            _ => [],
        },
        _ => [],
    };

    public JsonObject LoadedModel(Type modelType, IReadOnlyList<string> relations) => LoadedModel(modelType, RelationTree.From(relations));

    public (JsonObject Schema, JsonNode? Example) Resource(Type resourceType, IReadOnlyList<string> relations)
    {
        if (!typeof(ModelResource).IsAssignableFrom(resourceType))
            throw new ArgumentException($"[{resourceType.FullName}] is not a resource: expected a class extending ModelResource<TModel>", nameof(resourceType));

        var resource = (ModelResource)Injector.Instance.Instanciate(resourceType);
        var tree = RelationTree.From(relations);
        var example = ExampleOf(resource, ExampleModel(resource.ModelType, tree));

        var declared = new DeclaredKeys(
            resourceType.GetCustomAttribute<NullableKeysAttribute>()?.Keys ?? [],
            resourceType.GetCustomAttribute<OptionalKeysAttribute>()?.Keys ?? [],
            resourceType.GetCustomAttribute<MapKeysAttribute>()?.Keys ?? []);
        var schema = FromExample(example, declared, $"[{resourceType.Name}]", "what its ToOutput() answers", NullableColumnPaths(resource, tree, example));
        return (schema, example);
    }

    public JsonObject FromExample(JsonNode? example, DeclaredKeys declared, string owner, string source, IEnumerable<string>? inferredNullable = null)
    {
        var schema = FromData(example);
        WithMaps(schema, declared.Maps, "");

        var knownPaths = PathsOf(schema, "").ToHashSet();
        var objectPaths = PathsWhere(schema, "", child => child["properties"] is JsonObject).ToHashSet();
        var unknownKey = declared.All.FirstOrDefault(key => !knownPaths.Contains(key) && objectPaths.Contains(ParentPathOf(key)));
        if (unknownKey is not null)
            throw new InvalidOperationException($"{owner} declares the key [{unknownKey}], which is not in {source}");

        var mapPaths = PathsWhere(schema, "", child => child["additionalProperties"] is JsonObject).ToHashSet();
        var notAnObject = declared.Maps.FirstOrDefault(key => knownPaths.Contains(key) && !mapPaths.Contains(key));
        if (notAnObject is not null)
            throw new InvalidOperationException($"{owner} declares [{notAnObject}] as a map, but it is not an object in {source}");

        var keys = declared.WithNullable(inferredNullable ?? []);
        return WithDeclaredKeys(schema, keys.Nullable, keys.Optional, "");
    }

    static Model ExampleModel(Type modelType, RelationTree tree) =>
        ModelFactory.For(modelType).CopyWith(ModelFactory.SeedOf(modelType.FullName!), tree).MakeModel(null);

    static JsonNode? ExampleOf(ModelResource resource, Model model)
    {
        // A resource may load relations: on an empty database in dry-run mode, the example never reads a real row
        var exampleDatabase = new Database();
        var output = exampleDatabase.DryRun(() => Database.WithInstance(exampleDatabase, () => resource.OutputOf(model)));
        return JsonSerializer.SerializeToNode(output, Http.Response.JsonOptions);
    }

    // The keys that turn null when every nullable column of the example is null, its relations' included
    static IEnumerable<string> NullableColumnPaths(ModelResource resource, RelationTree tree, JsonNode? example)
    {
        var model = ExampleModel(resource.ModelType, tree);
        ClearNullableColumns(model);

        JsonNode? cleared;
        try
        {
            cleared = ExampleOf(resource, model);
        }
        catch (Exception)
        {
            // A ToOutput() reading a nullable column as always set cannot be told null: its keys keep their declared nullability
            return [];
        }

        return PathsTurnedNull(example, cleared, "");
    }

    static void ClearNullableColumns(Model model)
    {
        foreach (var field in model.GetFields().Values.Where(field => field.IsNullable && !field.IsPrimaryKey))
            model.Set(field.Name, null);

        foreach (var reference in model.References.Values)
        {
            IEnumerable<Model> related = reference switch
            {
                Model one => [one],
                IEnumerable<Model> many => many,
                _ => [],
            };
            foreach (var relatedModel in related)
                ClearNullableColumns(relatedModel);
        }
    }

    static IEnumerable<string> PathsTurnedNull(JsonNode? example, JsonNode? cleared, string path) => (example, cleared) switch
    {
        (not null, null) when path != "" => [path],
        (JsonObject values, JsonObject clearedValues) => values
            .Where(value => clearedValues.ContainsKey(value.Key))
            .SelectMany(value => PathsTurnedNull(value.Value, clearedValues[value.Key], path == "" ? value.Key : $"{path}.{value.Key}")),
        (JsonArray { Count: > 0 } items, JsonArray { Count: > 0 } clearedItems) => PathsTurnedNull(items[0], clearedItems[0], path == "" ? "*" : $"{path}.*"),
        _ => [],
    };

    static string ParentPathOf(string path) => path.LastIndexOf('.') is var separator && separator < 0 ? "" : path[..separator];

    JsonObject ModelSchema(Type modelType)
    {
        var prototype = Model.Instanciate(modelType);
        var properties = new JsonObject();
        foreach (var field in prototype.GetFields().Values)
            properties[field.Name] = FromRule(field.ToResponseRule());

        var required = new JsonArray([.. prototype.GetFields().Keys.Select(key => (JsonNode?)key)]);
        foreach (var relation in prototype.GetRelations())
            properties[relation.Name] = RelationSchema(prototype, relation, ModelRef(relation.TargetType));

        var example = ModelFactory.For(modelType).CopyWith(ModelFactory.SeedOf(modelType.FullName!), RelationTree.From([])).MakeModel(null);
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = required,
            ["example"] = JsonSerializer.SerializeToNode(example.DataToDictionary(), Http.Response.JsonOptions),
        };
    }

    JsonObject LoadedModel(Type modelType, RelationTree tree)
    {
        var reference = ModelRef(modelType);
        return tree.Children.Count == 0
            ? reference
            : new JsonObject { ["allOf"] = new JsonArray(reference, LoadedRelations(modelType, tree)) };
    }

    JsonObject LoadedRelations(Type modelType, RelationTree tree)
    {
        var prototype = Model.Instanciate(modelType);
        var properties = new JsonObject();
        foreach (var (name, subtree) in tree.Children)
        {
            var relation = prototype.GetRelation(name);
            properties[name] = RelationSchema(prototype, relation, LoadedModel(relation.TargetType, subtree));
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. tree.Children.Keys.Select(key => (JsonNode?)key)]),
        };
    }

    static JsonObject RelationSchema(Model owner, Relation relation, JsonObject target)
    {
        if (relation.HoldsMany)
            return ArrayOf(target);

        return AlwaysFindsItsTarget(owner, relation) ? target : new JsonObject { ["oneOf"] = new JsonArray(target, new JsonObject { ["type"] = "null" }) };
    }

    // A non-null key under a foreign key constraint on the target column cannot point to a missing row
    static bool AlwaysFindsItsTarget(Model owner, Relation relation) =>
        owner.GetFields().TryGetValue(relation.FromColumn, out var key)
            && !key.IsNullable
            && key.ReferenceField == relation.ToColumn
            && key.ReferenceTable == Model.Instanciate(relation.TargetType).GetTable();

    JsonObject FromObjectRule(ObjectParam rule)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var (key, child) in rule.Rules)
        {
            properties[key] = FromRule(child);
            if (!child.IsOptional)
                required.Add(key);
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0)
            schema["required"] = required;

        return schema;
    }

    JsonObject FromValueRule(Rule rule)
    {
        var metadata = rule.Metadata;
        var schema = metadata.GetValueOrDefault(Rule.MetaType) is string type ? FromValueType(type, metadata) : [];

        if (metadata.GetValueOrDefault(Rule.MetaEnum) is IEnumerable values and not string)
            schema["enum"] = new JsonArray([.. values.Cast<object?>().Select(value => JsonSerializer.SerializeToNode(value))]);
        if (metadata.GetValueOrDefault(Rule.MetaFormat) is string format)
            schema["format"] = format;

        // OpenAPI only bounds numbers: a range on a date or a string has no standard keyword
        var isNumber = schema["type"]?.GetValue<string>() is "number" or "integer";
        if (!isNumber)
            return schema;

        if (metadata.GetValueOrDefault(Rule.MetaMin) is { } minimum)
            schema["minimum"] = JsonSerializer.SerializeToNode(minimum);
        if (metadata.GetValueOrDefault(Rule.MetaMax) is { } maximum)
            schema["maximum"] = JsonSerializer.SerializeToNode(maximum);

        return schema;
    }

    JsonObject FromValueType(string type, IReadOnlyDictionary<string, object?> metadata) => type switch
    {
        "model" => ModelKey((Type)metadata[Rule.MetaModel]!),
        "integer" => new JsonObject { ["type"] = "integer" },
        "float" => new JsonObject { ["type"] = "number", ["format"] = "float" },
        "string" => new JsonObject { ["type"] = "string" },
        "email" => new JsonObject { ["type"] = "string", ["format"] = "email" },
        "boolean" => new JsonObject { ["type"] = "boolean" },
        "date" => new JsonObject { ["type"] = "string", ["format"] = "date" },
        "time" => new JsonObject { ["type"] = "string", ["pattern"] = Route.SlugFormats["time"] },
        "date-time" => new JsonObject
        {
            ["type"] = "string",
            ["anyOf"] = new JsonArray(new JsonObject { ["pattern"] = Route.SlugFormats["datetime"] }, new JsonObject { ["format"] = "date-time" }),
        },
        "hex" => new JsonObject { ["type"] = "string", ["pattern"] = Route.SlugFormats["hex"] },
        "uuid" => new JsonObject { ["type"] = "string", ["format"] = "uuid" },
        "base64" => new JsonObject { ["type"] = "string", ["contentEncoding"] = "base64" },
        _ => [],
    };

    JsonObject FromNonNullableType(Type type)
    {
        if (typeof(Model).IsAssignableFrom(type))
            return ModelRef(type);
        if (ScalarSchemaOf(type) is { } scalar)
            return scalar;
        if (DictionaryValueTypeOf(type) is { } valueType)
            return new JsonObject { ["type"] = "object", ["additionalProperties"] = FromType(valueType) };
        if (ItemTypeOf(type) is { } itemType)
            return ArrayOf(FromType(itemType));
        if (type == typeof(object) || type == typeof(JsonElement) || typeof(JsonNode).IsAssignableFrom(type))
            return [];

        return FromObjectType(type);
    }

    JsonObject FromObjectType(Type type)
    {
        // A type reached again while describing itself is left open rather than described forever
        if (!typesInProgress.Add(type))
            return [];

        try
        {
            var properties = new JsonObject();
            var required = new JsonArray();
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0))
            {
                if (property.IsDefined(typeof(JsonIgnoreAttribute)))
                    continue;

                var name = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? property.Name;
                var isNullable = nullability.Create(property).ReadState == NullabilityState.Nullable;
                properties[name] = FromType(property.PropertyType, isNullable);
                if (!isNullable && System.Nullable.GetUnderlyingType(property.PropertyType) is null)
                    required.Add(name);
            }

            var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
            if (required.Count > 0)
                schema["required"] = required;

            return schema;
        }
        finally
        {
            typesInProgress.Remove(type);
        }
    }

    static JsonObject? ScalarSchemaOf(Type type)
    {
        if (type.IsEnum)
            return new JsonObject { ["type"] = "integer" };

        return Type.GetTypeCode(type) switch
        {
            TypeCode.String or TypeCode.Char => new JsonObject { ["type"] = "string" },
            TypeCode.Boolean => new JsonObject { ["type"] = "boolean" },
            TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64 =>
                new JsonObject { ["type"] = "integer" },
            TypeCode.Single or TypeCode.Double or TypeCode.Decimal => new JsonObject { ["type"] = "number" },
            TypeCode.DateTime => new JsonObject { ["type"] = "string", ["format"] = "date-time" },
            _ when type == typeof(DateTimeOffset) => new JsonObject { ["type"] = "string", ["format"] = "date-time" },
            _ when type == typeof(DateOnly) => new JsonObject { ["type"] = "string", ["format"] = "date" },
            _ when type == typeof(TimeOnly) => new JsonObject { ["type"] = "string", ["format"] = "time" },
            _ when type == typeof(Guid) => new JsonObject { ["type"] = "string", ["format"] = "uuid" },
            _ => null,
        };
    }

    static Type? DictionaryValueTypeOf(Type type)
    {
        var dictionary = GenericInterfaceOf(type, typeof(IDictionary<,>)) ?? GenericInterfaceOf(type, typeof(IReadOnlyDictionary<,>));
        return dictionary?.GenericTypeArguments[0] == typeof(string) ? dictionary.GenericTypeArguments[1] : null;
    }

    static Type? ItemTypeOf(Type type) => GenericInterfaceOf(type, typeof(IEnumerable<>))?.GenericTypeArguments[0];

    static Type? GenericInterfaceOf(Type type, Type genericInterface)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == genericInterface)
            return type;

        return type.GetInterfaces().FirstOrDefault(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == genericInterface);
    }

    static JsonObject Nullable(JsonObject schema)
    {
        if (schema["type"] is not JsonValue type)
            return schema;

        schema["type"] = new JsonArray(type.GetValue<string>(), "null");
        if (schema["enum"] is JsonArray values)
            values.Add(null);

        return schema;
    }

    static IEnumerable<string> PathsOf(JsonObject schema, string path)
    {
        foreach (var (key, child) in ChildrenOf(schema))
        {
            var childPath = path == "" ? key : $"{path}.{key}";
            yield return childPath;
            foreach (var descendant in PathsOf(child, childPath))
                yield return descendant;
        }
    }

    // A map is described by the first of its values: the example shows one, the client gets any key
    static void WithMaps(JsonObject schema, IReadOnlyList<string> mapKeys, string path)
    {
        if (mapKeys.Contains(path) && schema["properties"] is JsonObject properties)
        {
            var values = properties.Select(property => property.Value).OfType<JsonObject>().FirstOrDefault()?.DeepClone() ?? new JsonObject();
            schema.Remove("properties");
            schema["additionalProperties"] = values;
        }

        foreach (var (key, child) in ChildrenOf(schema))
            WithMaps(child, mapKeys, path == "" ? key : $"{path}.{key}");
    }

    // A key under a value the example leaves null, such as a relation not loaded, cannot be checked: only object paths are
    static IEnumerable<string> PathsWhere(JsonObject schema, string path, Func<JsonObject, bool> predicate)
    {
        if (predicate(schema))
            yield return path;

        foreach (var (key, child) in ChildrenOf(schema))
        {
            foreach (var descendant in PathsWhere(child, path == "" ? key : $"{path}.{key}", predicate))
                yield return descendant;
        }
    }

    static JsonObject WithDeclaredKeys(JsonObject schema, IReadOnlyList<string> nullableKeys, IReadOnlyList<string> optionalKeys, string path)
    {
        foreach (var (key, child) in ChildrenOf(schema))
            WithDeclaredKeys(child, nullableKeys, optionalKeys, path == "" ? key : $"{path}.{key}");

        if (schema["properties"] is JsonObject properties)
        {
            var required = properties.Select(property => property.Key)
                .Where(key => !optionalKeys.Contains(path == "" ? key : $"{path}.{key}"))
                .Select(key => (JsonNode?)key)
                .ToArray();
            if (required.Length > 0)
                schema["required"] = new JsonArray(required);
        }

        return nullableKeys.Contains(path) ? Nullable(schema) : schema;
    }

    // RFC 3339 date-time, as DateTimeConfiguration writes it with its RFC 3339 output formats
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex Rfc3339DateTime();

    static IEnumerable<(string Key, JsonObject Child)> ChildrenOf(JsonObject schema) => schema switch
    {
        _ when schema["properties"] is JsonObject properties => properties.Select(property => (property.Key, (JsonObject)property.Value!)).ToList(),
        _ when schema["items"] is JsonObject items => [("*", items)],
        _ when schema["additionalProperties"] is JsonObject values => [("*", values)],
        _ => [],
    };
}
