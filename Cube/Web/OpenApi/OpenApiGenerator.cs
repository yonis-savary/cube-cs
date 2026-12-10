using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cube.Data.Models;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.OpenApi.Attributes;
using Cube.Web.Routing;

namespace Cube.Web.OpenApi;

public sealed partial class OpenApiGenerator(OpenApiConfiguration configuration)
{
    public const string Version = "3.1.0";

    static readonly string[] BodyMethods = ["POST", "PUT", "PATCH"];

    public JsonObject Generate(Router router, Action<string>? log = null)
    {
        router.LoadRoutes();
        return Generate(router.Routes, log);
    }

    public JsonObject Generate(IEnumerable<Route> routes, Action<string>? log = null)
    {
        log ??= _ => { };
        var schemas = new SchemaBuilder();
        var paths = new JsonObject();
        var operationIds = new Dictionary<string, string>();
        var sharedCallbacks = SharedCallbacksOf(routes.Where(route => SkipReasonOf(route) is null));

        foreach (var route in routes)
        {
            var path = TemplatedPath(route.Path);
            if (SkipReasonOf(route) is { } reason)
            {
                log($"Ignored {reason} route: {path}");
                continue;
            }

            foreach (var method in route.Methods)
            {
                log($"{method,-7} {route.Path}");
                var operation = OperationOf(route, schemas, log);
                var operationId = operation["operationId"]!.GetValue<string>();
                if (sharedCallbacks.Contains(route.Callback.Method))
                {
                    operationId += PascalCase(method);
                    operation["operationId"] = operationId;
                }

                var location = $"{method} {path}";
                if (operationIds.TryGetValue(operationId, out var existingLocation))
                    throw new InvalidOperationException($"Duplicate operationId [{operationId}] for {existingLocation} and {location}, give each its own callback method or [Endpoint(OperationId = ...)]");

                operationIds[operationId] = location;
                if (paths[path] is not JsonObject pathItem)
                    paths[path] = pathItem = [];
                pathItem[method.ToLowerInvariant()] = operation;
            }
        }

        return RootOf(paths, schemas);
    }

    JsonObject RootOf(JsonObject paths, SchemaBuilder schemas)
    {
        var root = new JsonObject
        {
            ["openapi"] = Version,
            ["info"] = new JsonObject { ["title"] = configuration.Title, ["version"] = configuration.Version },
            ["paths"] = paths,
        };

        var components = new JsonObject();
        var componentSchemas = schemas.ToComponentSchemas();
        if (componentSchemas.Count > 0)
            components["schemas"] = componentSchemas;

        if (configuration.SecurityScheme is { } scheme)
        {
            components["securitySchemes"] = new JsonObject { [scheme.ComponentName] = scheme.ToSchema() };
            root["security"] = new JsonArray(new JsonObject { [scheme.ComponentName] = new JsonArray() });
        }

        if (components.Count > 0)
            root["components"] = components;

        return root;
    }

    // A method serving several operations would give each the same operationId: they are told apart by their HTTP method
    static HashSet<MethodInfo> SharedCallbacksOf(IEnumerable<Route> routes) =>
        [.. routes
            .SelectMany(route => route.Methods.Select(_ => route.Callback.Method))
            .GroupBy(method => method)
            .Where(operations => operations.Count() > 1)
            .Select(operations => operations.Key)];

    static string PascalCase(string httpMethod) => httpMethod[..1].ToUpperInvariant() + httpMethod[1..].ToLowerInvariant();

    static string? SkipReasonOf(Route route)
    {
        var method = route.Callback.Method;
        if (method.IsDefined(typeof(HiddenAttribute)) || method.DeclaringType?.IsDefined(typeof(HiddenAttribute)) == true)
            return "hidden";
        if (IsLambda(method) && !method.IsDefined(typeof(EndpointAttribute)))
            return "lambda (without [Endpoint])";
        if (route.Methods.Count == 0)
            return "any-method (OpenAPI documents one operation per method)";

        return null;
    }

    static JsonObject OperationOf(Route route, SchemaBuilder schemas, Action<string> log)
    {
        var method = route.Callback.Method;
        var operation = new JsonObject();

        if (method.GetCustomAttribute<EndpointAttribute>() is { } endpoint)
        {
            operation["summary"] = endpoint.Summary;
            operation["description"] = endpoint.Description;
            operation["operationId"] = endpoint.OperationId ?? CamelCase(endpoint.Summary);
        }
        else
        {
            operation["summary"] = method.Name;
            operation["description"] = $"{method.DeclaringType?.Name}.{method.Name}";
            operation["operationId"] = CamelCase(method.Name);
        }

        var request = RequestPrototypeOf(method);
        var parameters = ParametersOf(route, request, schemas, log);
        if (parameters.Count > 0)
            operation["parameters"] = parameters;

        var isBodyRoute = route.Methods.All(BodyMethods.Contains);
        if (isBodyRoute && RequestBodyOf(method, request, schemas, log) is { } requestBody)
            operation["requestBody"] = requestBody;

        var responses = ResponsesOf(route, request, schemas);
        if (responses.Count > 0)
            operation["responses"] = responses;

        return operation;
    }

    static JsonArray ParametersOf(Route route, Request? request, SchemaBuilder schemas, Action<string> log)
    {
        var parameters = new JsonArray();
        var methodParameters = route.Callback.Method.GetParameters();
        var slugs = SlugsOf(route.Path);

        for (var index = 0; index < slugs.Count; index++)
        {
            var (type, name) = slugs[index];
            log($" - Adding [{name}] slug");
            parameters.Add(new JsonObject
            {
                ["name"] = name,
                ["in"] = "path",
                ["required"] = true,
                ["schema"] = type is not null ? SchemaBuilder.FromSlugType(type) : SlugSchemaOf(methodParameters.ElementAtOrDefault(index + 1), schemas),
            });
        }

        var queryNames = new HashSet<string>();
        foreach (var (key, rule) in QueryRulesOf(route, request, log))
        {
            if (!queryNames.Add(key))
                continue;

            log($" - Adding query [{key}] param");
            parameters.Add(new JsonObject { ["name"] = key, ["in"] = "query", ["required"] = !rule.IsOptional, ["schema"] = schemas.FromRule(rule) });
        }

        foreach (var declared in route.Callback.Method.GetCustomAttributes<QueryParameterAttribute>())
        {
            if (!queryNames.Add(declared.Name))
                throw new InvalidOperationException($"The query parameter [{declared.Name}] of {route.Path} is declared twice, by [QueryParameter] and by the rules of its request or another [QueryParameter]");

            log($" - Adding query [{declared.Name}] param");
            var parameter = new JsonObject { ["name"] = declared.Name, ["in"] = "query", ["required"] = declared.Required, ["schema"] = schemas.FromType(declared.Type) };
            if (declared.Description is not null)
                parameter["description"] = declared.Description;

            parameters.Add(parameter);
        }

        return parameters;
    }

    static IEnumerable<(string Key, Rule Rule)> QueryRulesOf(Route route, Request? request, Action<string> log)
    {
        if (request is null)
            yield break;

        foreach (var (key, rule) in request.GetQueryRules()?.Rules ?? new Dictionary<string, Rule>())
            yield return (key, rule);

        var hasQuery = route.Methods.Any(method => !BodyMethods.Contains(method));
        if (!hasQuery || request.GetValidatedSource() != RequestSource.Merged || request.GetRules() is not { } rules)
            yield break;
        if (rules is not ObjectParam objectRules)
        {
            log($" - Warning: the request rules of {route.Path} are a single {rules.GetType().Name}, only an object gives query parameters");
            yield break;
        }

        foreach (var (key, rule) in objectRules.Rules)
            yield return (key, rule);
    }

    static JsonObject SlugSchemaOf(ParameterInfo? parameter, SchemaBuilder schemas)
    {
        if (parameter is null)
            return [];

        var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
        return typeof(Model).IsAssignableFrom(type) ? schemas.ModelKey(type) : schemas.FromType(type);
    }

    static JsonObject? RequestBodyOf(MethodInfo method, Request? request, SchemaBuilder schemas, Action<string> log)
    {
        var rawBody = method.GetCustomAttribute<RawBodyAttribute>();
        if (rawBody is null && request?.GetValidatedSource() == RequestSource.RawBody)
            rawBody = new RawBodyAttribute();
        if (rawBody is not null)
        {
            log($" - Adding raw [{rawBody.MimeType}] body");
            var body = new JsonObject
            {
                ["required"] = true,
                ["content"] = new JsonObject { [rawBody.MimeType] = new JsonObject { ["schema"] = new JsonObject { ["type"] = "string", ["format"] = "binary" } } },
            };
            if (rawBody.Description is not null)
                body["description"] = rawBody.Description;

            return body;
        }

        if (request?.GetRules() is not { } rules)
            return null;

        foreach (var key in (rules as ObjectParam)?.Rules.Keys ?? [])
            log($" - Adding body request [{key}] parameter");

        return new JsonObject
        {
            ["required"] = true,
            ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schemas.FromRule(rules) } },
        };
    }

    static JsonObject ResponsesOf(Route route, Request? request, SchemaBuilder schemas)
    {
        var method = route.Callback.Method;
        var responses = new JsonObject();

        // From the least to the most specific: a later declaration of the same status code replaces an earlier one
        foreach (var middleware in route.Middlewares)
            AddClassResponses(responses, middleware, schemas);
        if (method.DeclaringType is { } declaringType && !IsLambda(method))
            AddClassResponses(responses, declaringType, schemas);

        if (request?.GetRules() is not null)
        {
            responses[StatusCode.UnprocessableContent.ToString()] = new JsonObject
            {
                ["description"] = "The request does not follow its rules, errors are keyed by field",
                ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schemas.ValidationErrorsRef() } },
            };
        }

        if (ReceivesAModelSlug(route))
            responses[StatusCode.NotFound.ToString()] = new JsonObject { ["description"] = "No item matches the given slug" };

        AddReturnTypeResponses(responses, method, schemas);
        AddDeclaredResponses(responses, method, schemas);
        return responses;
    }

    static void AddClassResponses(JsonObject responses, Type type, SchemaBuilder schemas)
    {
        if (type.BaseType is { } baseType)
            AddClassResponses(responses, baseType, schemas);

        AddDeclaredResponses(responses, type, schemas);
    }

    static void AddDeclaredResponses(JsonObject responses, MemberInfo source, SchemaBuilder schemas)
    {
        foreach (var sameStatus in source.GetCustomAttributes<ResponseAttribute>(false).GroupBy(attribute => attribute.Status))
            responses[sameStatus.Key.ToString()] = DescribeTogether(source, [.. sameStatus], schemas);
    }

    static JsonObject DescribeTogether(MemberInfo source, List<ResponseAttribute> attributes, SchemaBuilder schemas) => attributes switch
    {
        [var single] => single.Describe(schemas),
        _ when attributes.All(attribute => attribute is ResourceResponseAttribute) => ResourceResponseAttribute.DescribeTogether([.. attributes.Cast<ResourceResponseAttribute>()], schemas),
        _ => throw new InvalidOperationException($"[{source.Name}] declares {attributes.Count} responses of status {attributes[0].Status}: only resource responses with a Key can share one"),
    };

    static void AddReturnTypeResponses(JsonObject responses, MethodInfo method, SchemaBuilder schemas)
    {
        var returnType = AwaitedTypeOf(method.ReturnType);
        if (returnType is null)
        {
            responses[StatusCode.NoContent.ToString()] = NoContent();
            return;
        }

        var isUndescribed = returnType == typeof(object) || typeof(Response).IsAssignableFrom(returnType);
        if (isUndescribed)
            return;

        var isNullable = new NullabilityInfoContext().Create(method.ReturnParameter) is var nullability
            && (nullability.ReadState == NullabilityState.Nullable || nullability.GenericTypeArguments.FirstOrDefault()?.ReadState == NullabilityState.Nullable);
        var isModel = typeof(Model).IsAssignableFrom(returnType);

        responses[StatusCode.Ok.ToString()] = new JsonObject
        {
            ["description"] = "",
            ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schemas.FromType(returnType, isNullable && !isModel) } },
        };
        if (isModel && isNullable)
            responses[StatusCode.NoContent.ToString()] = NoContent();
    }

    static Type? AwaitedTypeOf(Type returnType)
    {
        if (returnType == typeof(void) || returnType == typeof(Task) || returnType == typeof(ValueTask))
            return null;

        var isAwaitable = returnType.IsGenericType && (returnType.GetGenericTypeDefinition() == typeof(Task<>) || returnType.GetGenericTypeDefinition() == typeof(ValueTask<>));
        return isAwaitable ? returnType.GenericTypeArguments[0] : returnType;
    }

    static JsonObject NoContent() => new() { ["description"] = "No content" };

    static bool ReceivesAModelSlug(Route route) =>
        route.Callback.Method.GetParameters()
            .Skip(1)
            .Take(SlugsOf(route.Path).Count)
            .Any(parameter => typeof(Model).IsAssignableFrom(Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType));

    static Request? RequestPrototypeOf(MethodInfo method)
    {
        var requestType = method.GetParameters().FirstOrDefault()?.ParameterType;
        var isRequestSubclass = requestType is not null && requestType != typeof(Request) && typeof(Request).IsAssignableFrom(requestType);
        return isRequestSubclass ? Request.FromRequest(requestType!, new Request("GET", "/")) : null;
    }

    static List<(string? Type, string Name)> SlugsOf(string path) =>
        [.. path.Split('/')
            .Where(part => part.Length > 2 && part[0] == '{' && part[^1] == '}')
            .Select(part => part[1..^1])
            .Select(slug => slug.IndexOf(':') is var separator && separator < 0 ? ((string?)null, slug) : (slug[..separator], slug[(separator + 1)..]))];

    static string TemplatedPath(string path) => TypedSlug().Replace(path, "{$1}");

    static bool IsLambda(MethodInfo method) => method.Name.Contains('<');

    static string CamelCase(string text)
    {
        var joined = WordSeparator().Replace(text, match => match.Groups[1].Value.ToUpperInvariant());
        return joined.Length == 0 ? joined : char.ToLowerInvariant(joined[0]) + joined[1..];
    }

    [GeneratedRegex(@"\{[^/{}]+:([^/{}:]+)\}")]
    private static partial Regex TypedSlug();

    [GeneratedRegex("[ _-](.)")]
    private static partial Regex WordSeparator();
}
