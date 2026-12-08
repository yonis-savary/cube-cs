using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cube.Data.Dtos.Client;
using Cube.Data.Dtos.Types;

namespace Cube.Data.Dtos;

public sealed partial class OpenApiSource(JsonObject document, IReadOnlyList<string>? endpoints = null, string? documentUrl = null)
{
    public const string OutputNamespace = "Refs.Output";
    public const string InputNamespace = "Refs.Input";
    public const string RequestsNamespace = "Http.Requests";
    public const string ResponsesNamespace = "Http.Responses";

    const string SchemasPointer = "#/components/schemas/";
    static readonly string[] Methods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];
    static readonly string[] BodyMethods = ["POST", "PUT", "PATCH"];

    readonly IReadOnlyList<string> endpoints = endpoints ?? [];
    readonly Dictionary<string, DtoClass> classes = [];
    readonly Dictionary<string, DtoType> referenceTypes = [];
    readonly List<ClientOperation> clientOperations = [];
    readonly HashSet<string> operationNames = [];
    bool isRead;

    public IReadOnlyList<DtoClass> ToClasses()
    {
        Read();
        return [.. classes.Values];
    }

    public DtoClient ToClient()
    {
        Read();
        var url = ServerUrl();
        return new DtoClient(url, Authentications(), clientOperations, ServerVariablesOf(url));
    }

    public IReadOnlyList<string> UnmatchedEndpoints()
    {
        var operations = Operations();
        return [.. endpoints.Where(endpoint => !operations.Any(operation => Matches(operation.Route, operation.Operation, endpoint)))];
    }

    void Read()
    {
        if (isRead)
            return;
        isRead = true;

        if (endpoints.Count == 0)
        {
            foreach (var (name, _) in document["components"]?["schemas"] as JsonObject ?? [])
                TypeOfReference(SchemasPointer + name.Replace("~", "~0").Replace("/", "~1"), DtoDirection.Output);
        }

        foreach (var (route, operation) in Operations())
        {
            var isSelected = endpoints.Count == 0 || endpoints.Any(endpoint => Matches(route, operation, endpoint));
            if (isSelected)
                AddOperation(route, operation);
        }
    }

    List<(string Route, JsonObject Operation)> Operations()
    {
        var operations = new List<(string, JsonObject)>();
        foreach (var (path, pathItemNode) in document["paths"] as JsonObject ?? [])
        {
            var pathItem = Resolve(pathItemNode as JsonObject ?? []);
            foreach (var method in Methods)
            {
                if (pathItem[method] is not JsonObject operation)
                    continue;

                var merged = (JsonObject)operation.DeepClone();
                merged["parameters"] = MergeParameters(pathItem["parameters"] as JsonArray, operation["parameters"] as JsonArray);
                operations.Add(($"{method.ToUpperInvariant()} {path}", merged));
            }
        }

        return operations;
    }

    // An operation parameter overrides the path item one of the same name and location
    JsonArray MergeParameters(JsonArray? pathItemParameters, JsonArray? operationParameters)
    {
        var parameters = new Dictionary<string, JsonObject>();
        foreach (var node in (pathItemParameters ?? []).Concat(operationParameters ?? []))
        {
            var parameter = Resolve(node as JsonObject ?? []);
            parameters[$"{StringOf(parameter["in"])}:{StringOf(parameter["name"])}"] = parameter;
        }

        return new JsonArray([.. parameters.Values.Select(parameter => (JsonNode?)parameter.DeepClone())]);
    }

    static bool Matches(string route, JsonObject operation, string endpoint)
    {
        endpoint = Whitespace().Replace(endpoint.Trim(), " ");
        if (endpoint == StringOf(operation["operationId"]))
            return true;

        var separator = endpoint.IndexOf(' ');
        return separator > 0 && $"{endpoint[..separator].ToUpperInvariant()}{endpoint[separator..]}" == route;
    }

    void AddOperation(string route, JsonObject operation)
    {
        var separator = route.IndexOf(' ');
        var (method, path) = (route[..separator], route[(separator + 1)..]);
        var name = DtoNames.Unique(DtoNames.PascalCase(StringOf(operation["operationId"]) ?? $"{method.ToLowerInvariant()} {path}"), operationNames);

        // Every placeholder of the path is an argument, typed as a string when the document forgets to declare it
        var pathParameters = Placeholder().Matches(path).Select(match => match.Groups[1].Value).Distinct()
            .ToDictionary(placeholder => placeholder, DtoType (_) => new ScalarType(Scalar.String));

        var queryParameters = new List<DtoProperty>();
        var queryDelimiters = new Dictionary<string, string>();
        foreach (var parameter in (operation["parameters"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var parameterName = StringOf(parameter["name"]) ?? "";
            var location = StringOf(parameter["in"]);
            var schema = parameter["schema"] as JsonObject ?? [];
            var type = TypeOf(schema, RequestsNamespace, $"{name}Request{DtoNames.PascalCase(parameterName)}", DtoDirection.Input);

            if (location == "path" && pathParameters.ContainsKey(parameterName))
                pathParameters[parameterName] = type;
            if (location != "query")
                continue;

            queryParameters.Add(new DtoProperty(parameterName, type, IsNullable(schema), parameter["required"]?.GetValue<bool>() == true));
            if (type is ListType && DelimiterOf(parameter) is { } delimiter)
                queryDelimiters[parameterName] = delimiter;
        }

        var body = BodyMethods.Contains(method) ? JsonSchemaOf(Resolve(operation["requestBody"] as JsonObject ?? [])) : null;

        DtoType? request = null;
        if (body is not null)
        {
            request = TypeOf(body, RequestsNamespace, $"{name}Request", DtoDirection.Input);
        }
        else if (queryParameters.Count > 0)
        {
            AddClass(new DtoClass($"{name}Request", queryParameters, DtoDirection.Input, RequestsNamespace));
            request = new ClassType($"{name}Request", RequestsNamespace);
        }

        var response = ResponseSchemaOf(operation);
        var requestRequired = body is not null
            ? Resolve(operation["requestBody"] as JsonObject ?? [])["required"]?.GetValue<bool>() == true
            : queryParameters.Any(parameter => parameter.IsRequired);

        clientOperations.Add(new ClientOperation(
            name,
            method,
            path,
            [.. pathParameters.Select(pair => (pair.Key, pair.Value))],
            request,
            body is null && request is not null,
            requestRequired,
            body is not null ? queryParameters : [],
            response is null ? null : TypeOf(response, ResponsesNamespace, $"{name}Response", DtoDirection.Output),
            SecurityOf(operation),
            queryDelimiters));
    }

    // Items are joined only when explode is false, which OpenAPI defaults to true for the form style alone
    static string? DelimiterOf(JsonObject parameter)
    {
        var style = StringOf(parameter["style"]) ?? "form";
        var explode = parameter["explode"]?.GetValue<bool>() ?? style == "form";
        if (explode)
            return null;

        return style switch
        {
            "form" => ",",
            "spaceDelimited" => " ",
            "pipeDelimited" => "|",
            _ => null,
        };
    }

    JsonObject? ResponseSchemaOf(JsonObject operation)
    {
        foreach (var (status, response) in operation["responses"] as JsonObject ?? [])
        {
            if (!SuccessStatus().IsMatch(status))
                continue;
            if (JsonSchemaOf(Resolve(response as JsonObject ?? [])) is { } schema)
                return schema;
        }

        return null;
    }

    static JsonObject? JsonSchemaOf(JsonObject bodyOrResponse)
    {
        foreach (var (mediaType, media) in bodyOrResponse["content"] as JsonObject ?? [])
        {
            if (JsonMediaType().IsMatch(mediaType) && media?["schema"] is JsonObject schema)
                return schema;
        }

        return null;
    }

    DtoType TypeOfReference(string pointer, DtoDirection direction)
    {
        var key = $"{direction}{pointer}";
        if (referenceTypes.TryGetValue(key, out var known))
            return known;

        var schema = ResolvePointer(pointer);
        var name = DtoNames.PascalCase(Uri.UnescapeDataString(pointer[(pointer.LastIndexOf('/') + 1)..]).Replace("~1", "/").Replace("~0", "~"));
        var @namespace = direction == DtoDirection.Input ? InputNamespace : OutputNamespace;

        // Set before recursing, so that a schema referring to itself is typed by its own class, or as mixed
        if (!IsClass(schema))
        {
            referenceTypes[key] = MixedType.Instance;
            return referenceTypes[key] = TypeOf(schema, @namespace, name, direction);
        }

        referenceTypes[key] = new ClassType(name, @namespace);
        AddClass(BuildClass(@namespace, name, schema, direction));
        return referenceTypes[key];
    }

    DtoType TypeOf(JsonNode? node, string @namespace, string name, DtoDirection direction)
    {
        if (node is not JsonObject schema)
            return MixedType.Instance;
        if (StringOf(schema["$ref"]) is { } pointer)
            return TypeOfReference(pointer, direction);

        var variants = NonNullVariantsOf(schema);
        if (variants.Count > 0)
            return variants.Count == 1 ? TypeOf(variants[0], @namespace, name, direction) : MixedType.Instance;
        if (schema["allOf"] is JsonArray { Count: 1 } allOf && schema["properties"] is null)
            return TypeOf(allOf[0], @namespace, name, direction);
        if (IsObject(schema))
            return ObjectTypeOf(schema, @namespace, name, direction);

        var types = TypesOf(schema).Where(type => type != "null").ToList();
        if (types.Count != 1)
            return MixedType.Instance;

        return types[0] switch
        {
            "array" => new ListType(TypeOf(schema["items"], @namespace, $"{name}Item", direction)),
            "string" => new ScalarType(Scalar.String),
            "integer" => new ScalarType(Scalar.Int),
            "number" => new ScalarType(Scalar.Float),
            "boolean" => new ScalarType(Scalar.Bool),
            _ => MixedType.Instance,
        };
    }

    DtoType ObjectTypeOf(JsonObject schema, string @namespace, string name, DtoDirection direction)
    {
        if (IsClass(schema))
        {
            AddClass(BuildClass(@namespace, name, schema, direction));
            return new ClassType(name, @namespace);
        }

        return new MapType(schema["additionalProperties"] is JsonObject additionalProperties
            ? TypeOf(additionalProperties, @namespace, $"{name}Value", direction)
            : MixedType.Instance);
    }

    // A readOnly property is never sent, a writeOnly one never received
    DtoClass BuildClass(string @namespace, string name, JsonObject schema, DtoDirection direction)
    {
        var required = RequiredOf(schema);
        var excluded = direction == DtoDirection.Input ? "readOnly" : "writeOnly";

        var properties = new List<DtoProperty>();
        foreach (var (key, propertySchema) in PropertiesOf(schema))
        {
            var isExcluded = propertySchema is JsonObject described && Resolve(described)[excluded]?.GetValue<bool>() == true;
            if (isExcluded)
                continue;

            properties.Add(new DtoProperty(
                key,
                TypeOf(propertySchema, @namespace, name + DtoNames.PascalCase(key), direction),
                IsNullable(propertySchema),
                required.Contains(key)));
        }

        return new DtoClass(name, properties, direction, @namespace);
    }

    void AddClass(DtoClass dto)
    {
        var fullName = dto.Namespace == "" ? dto.Name : $"{dto.Namespace}.{dto.Name}";
        if (!classes.TryAdd(fullName, dto))
            throw new InvalidOperationException($"Two schemas of the OpenAPI document generate the record [{fullName}]: rename one of them or select the endpoints to generate");
    }

    // A relative server URL is relative to where the document was fetched from, unknown for a file
    string? ServerUrl()
    {
        if (document["servers"]?[0]?["url"] is not JsonValue urlValue || StringOf(urlValue) is not { } url)
            return null;
        if (AbsoluteUrl().IsMatch(url))
            return url.TrimEnd('/');
        if (documentUrl is null || DocumentLocation().Match(documentUrl) is not { Success: true } location)
            return null;

        var (scheme, host, documentPath) = (location.Groups[1].Value, location.Groups[2].Value, location.Groups[3].Value);
        if (url.StartsWith("//", StringComparison.Ordinal))
            return (scheme + url).TrimEnd('/');

        var path = url.StartsWith('/') ? url : documentPath[..(documentPath.LastIndexOf('/') + 1)] + url;
        var segments = new List<string>();
        foreach (var segment in path.Split('/'))
        {
            if (segment == "..")
            {
                if (segments.Count > 0)
                    segments.RemoveAt(segments.Count - 1);
                continue;
            }

            if (segment is not "." and not "")
                segments.Add(segment);
        }

        return $"{scheme}//{host}/{string.Join('/', segments)}".TrimEnd('/');
    }

    List<ServerVariable> ServerVariablesOf(string? url)
    {
        if (url is null)
            return [];

        var declared = document["servers"]?[0]?["variables"] as JsonObject ?? [];
        return [.. Placeholder().Matches(url).Select(match => match.Groups[1].Value).Distinct()
            .Select(name => new ServerVariable(name, declared[name]?["default"] is JsonValue value ? value.ToString() : null))];
    }

    // oauth2 and openIdConnect flows are not run: the configured credential is sent as a bearer token
    Dictionary<string, ClientAuthentication> Authentications()
    {
        var authentications = new Dictionary<string, ClientAuthentication>();
        foreach (var (name, node) in document["components"]?["securitySchemes"] as JsonObject ?? [])
        {
            var scheme = Resolve(node as JsonObject ?? []);
            ClientAuthentication? authentication = StringOf(scheme["type"]) switch
            {
                "apiKey" => new ClientAuthentication(StringOf(scheme["in"]) ?? "header", StringOf(scheme["name"]) ?? name),
                "http" when StringOf(scheme["scheme"])?.ToLowerInvariant() == "basic" => new ClientAuthentication("header", "Authorization", "Basic "),
                "http" when StringOf(scheme["scheme"])?.ToLowerInvariant() == "bearer" => new ClientAuthentication("header", "Authorization", "Bearer "),
                "oauth2" or "openIdConnect" => new ClientAuthentication("header", "Authorization", "Bearer "),
                _ => null,
            };

            if (authentication is not null)
                authentications[name] = authentication;
        }

        return authentications;
    }

    // The operation's own security overrides the document's, and an empty one requires nothing
    List<string> SecurityOf(JsonObject operation)
    {
        var requirements = operation["security"] as JsonArray ?? document["security"] as JsonArray ?? [];
        var supported = Authentications();
        return [.. requirements.OfType<JsonObject>().SelectMany(requirement => requirement.Select(pair => pair.Key)).Where(supported.ContainsKey).Distinct()];
    }

    bool IsClass(JsonObject schema) => IsObject(schema) && PropertiesOf(schema).Count > 0;

    bool IsObject(JsonObject schema) => IsObject(schema, []);

    // An allOf part met again along the way adds nothing to the union, which keeps a cycle of parts from recursing forever
    bool IsObject(JsonObject schema, HashSet<JsonObject> visited)
    {
        schema = Resolve(schema);
        if (!visited.Add(schema))
            return false;

        return TypesOf(schema).Contains("object")
            || schema["properties"] is not null
            || (schema["allOf"] as JsonArray ?? []).OfType<JsonObject>().Any(part => IsObject(part, visited));
    }

    List<(string Key, JsonNode? Schema)> PropertiesOf(JsonObject schema) => PropertiesOf(schema, []);

    List<(string Key, JsonNode? Schema)> PropertiesOf(JsonObject schema, HashSet<JsonObject> visited)
    {
        schema = Resolve(schema);
        var properties = new List<(string Key, JsonNode? Schema)>();
        if (!visited.Add(schema))
            return properties;

        foreach (var part in (schema["allOf"] as JsonArray ?? []).OfType<JsonObject>())
            properties.AddRange(PropertiesOf(part, visited));
        foreach (var (key, property) in schema["properties"] as JsonObject ?? [])
            properties.Add((key, property));

        return [.. properties.GroupBy(property => property.Key).Select(group => group.Last())];
    }

    HashSet<string> RequiredOf(JsonObject schema) => RequiredOf(schema, []);

    HashSet<string> RequiredOf(JsonObject schema, HashSet<JsonObject> visited)
    {
        schema = Resolve(schema);
        if (!visited.Add(schema))
            return [];

        var required = (schema["required"] as JsonArray ?? []).Select(StringOf).OfType<string>().ToHashSet();
        foreach (var part in (schema["allOf"] as JsonArray ?? []).OfType<JsonObject>())
            required.UnionWith(RequiredOf(part, visited));

        return required;
    }

    bool IsNullable(JsonNode? node) => IsNullable(node, []);

    bool IsNullable(JsonNode? node, HashSet<JsonObject> visited)
    {
        if (node is not JsonObject schema)
            return true;
        if (!visited.Add(schema))
            return false;

        var declaresNull = schema["nullable"]?.GetValue<bool>() == true
            || TypesOf(schema).Contains("null")
            || (schema["enum"] as JsonArray ?? []).Any(value => value is null)
            || VariantsOf(schema).Count > NonNullVariantsOf(schema).Count;
        if (declaresNull)
            return true;
        if (schema["$ref"] is not null)
            return IsNullable(Resolve(schema), visited);

        return schema["allOf"] is JsonArray { Count: 1 } allOf && IsNullable(allOf[0], visited);
    }

    static List<JsonNode?> VariantsOf(JsonObject schema) =>
        [.. (schema["oneOf"] as JsonArray ?? []).Concat(schema["anyOf"] as JsonArray ?? [])];

    static List<JsonNode?> NonNullVariantsOf(JsonObject schema) =>
        [.. VariantsOf(schema).Where(variant => variant is not JsonObject described || TypesOf(described) is not ["null"])];

    static List<string> TypesOf(JsonObject schema) => schema["type"] switch
    {
        JsonArray types => [.. types.Select(StringOf).OfType<string>()],
        JsonValue type when StringOf(type) is { } single => [single],
        _ => [],
    };

    JsonObject Resolve(JsonObject schema)
    {
        var followed = new List<string>();
        while (StringOf(schema["$ref"]) is { } pointer)
        {
            if (followed.Contains(pointer))
                throw new InvalidOperationException($"Reference [{pointer}] leads back to itself ({string.Join(" -> ", followed.Append(pointer))}): a $ref cycle points to no schema");

            followed.Add(pointer);
            schema = ResolvePointer(pointer);
        }

        return schema;
    }

    JsonObject ResolvePointer(string pointer)
    {
        if (!pointer.StartsWith("#/", StringComparison.Ordinal))
            throw new InvalidOperationException($"Unsupported reference [{pointer}]: only references inside the document (#/...) are supported");

        JsonNode target = document;
        foreach (var segment in pointer[2..].Split('/'))
        {
            var key = Uri.UnescapeDataString(segment).Replace("~1", "/").Replace("~0", "~");
            target = target[key] as JsonObject
                ?? throw new InvalidOperationException($"Reference [{pointer}] does not point to an object of the OpenAPI document");
        }

        return (JsonObject)target;
    }

    static string? StringOf(JsonNode? node) => node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\{([^}]+)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"^2(\d\d|XX)$")]
    private static partial Regex SuccessStatus();

    [GeneratedRegex(@"[/+]json\b")]
    private static partial Regex JsonMediaType();

    [GeneratedRegex("^https?://", RegexOptions.IgnoreCase)]
    private static partial Regex AbsoluteUrl();

    [GeneratedRegex("^(https?:)//([^/?#]+)([^?#]*)", RegexOptions.IgnoreCase)]
    private static partial Regex DocumentLocation();
}
