using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Cube.Core;
using Cube.Core.Exceptions;
using Cube.Data.Models;
using Cube.Env.Logging;
using Cube.Web.Http;
using Cube.Web.OpenApi.Attributes;
using Microsoft.Extensions.Logging;

namespace Cube.Web.Routing;

public sealed partial class Route : IRouteElement
{
    public const string FileExtra = "route:file";

    public static readonly IReadOnlyDictionary<string, string> SlugFormats = new Dictionary<string, string>
    {
        ["int"] = @"\d+",
        ["float"] = @"\d+(?:\.\d+)?",
        ["any"] = ".*",
        ["date"] = @"\d{4}\-\d{2}\-\d{2}",
        ["time"] = @"\d{2}\:\d{2}\:\d{2}",
        ["datetime"] = @"\d{4}\-\d{2}\-\d{2} \d{2}\:\d{2}\:\d{2}",
        ["hex"] = "[0-9a-fA-F]+",
        ["uuid"] = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
    };

    readonly List<Type> middlewares;
    readonly Dictionary<string, object?> extras;
    PathPattern? pattern;

    public Route(string path, Delegate callback, IEnumerable<string>? methods = null, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null)
    {
        Path = path != "/" && path.EndsWith('/') ? path[..^1] : path;
        Callback = callback;
        Methods = (methods ?? []).Select(method => method.ToUpperInvariant()).ToArray();
        this.middlewares = [.. RouterCallStack.AssertMiddlewares(middlewares ?? [])];
        this.extras = new Dictionary<string, object?>(extras ?? new Dictionary<string, object?>());
    }

    public string Path { get; private set; }

    public Delegate Callback { get; }

    public IReadOnlyList<string> Methods { get; }

    public IReadOnlyList<Type> Middlewares => middlewares;

    public IReadOnlyDictionary<string, object?> Extras => extras;

    public static Route Any(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, [], middlewares, extras);

    public static Route Get(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, ["GET"], middlewares, extras);

    public static Route Post(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, ["POST"], middlewares, extras);

    public static Route Put(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, ["PUT"], middlewares, extras);

    public static Route Patch(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, ["PATCH"], middlewares, extras);

    public static Route Delete(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, ["DELETE"], middlewares, extras);

    public static Route Options(string path, Delegate callback, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, callback, ["OPTIONS"], middlewares, extras);

    public static Route File(string path, string file, IEnumerable<Type>? middlewares = null, IReadOnlyDictionary<string, object?>? extras = null) =>
        new(path, ServeFile, ["GET"], middlewares, new Dictionary<string, object?>(extras ?? new Dictionary<string, object?>()) { [FileExtra] = file });

    [Hidden]
    static Response ServeFile(Request request)
    {
        var file = System.IO.Path.GetFullPath((string)request.Route!.Extras[FileExtra]!);
        if (System.IO.File.Exists(file))
            return Response.File(file);

        Logger.Instance.LogError("Could not find file {File} to serve, answering 404", file);
        return Response.NotFound();
    }

    // RFC 9110 §9.3.2: a route serving GET serves HEAD as well, the server drops the body
    public bool AcceptsMethod(string method)
    {
        method = method.ToUpperInvariant();
        return Methods.Count == 0 || Methods.Contains(method) || (method == "HEAD" && Methods.Contains("GET"));
    }

    // The methods an Allow header lists for this route
    internal IEnumerable<string> AllowedMethods() =>
        Methods.Contains("GET") && !Methods.Contains("HEAD") ? [.. Methods, "HEAD"] : Methods;

    public IReadOnlyDictionary<string, string>? MatchPath(string requestPath)
    {
        var path = DecodeExceptSeparators(requestPath);

        // A path without slug is compared as is, without building its regex
        if (!Path.Contains('{'))
            return Path == path ? new Dictionary<string, string>() : null;

        pattern ??= PathPattern.From(Path);
        return pattern.Match(path);
    }

    // "%2F" and "%25" stay encoded until a slug value is read, so a slug never gains a "/" nor gets decoded twice
    static string DecodeExceptSeparators(string path) =>
        path.Contains('%') ? EncodedRun().Replace(path, run => Uri.UnescapeDataString(run.Value)) : path;

    public string BuildPath(params object?[] values)
    {
        var remaining = new Queue<object?>(values);
        return SlugPart().Replace(Path, _ => FormatSlugValue(remaining.Count > 0 ? remaining.Dequeue() : null));
    }

    public Task<Response> Invoke(Request request, Injector? injector = null)
    {
        injector ??= Injector.Instance;
        request.Route = this;

        return new RouterCallStack(next => CallWithDependencies(next, injector), middlewares, injector).Invoke(request);
    }

    IEnumerable<Route> IRouteElement.GetRoutes() => [this];

    RouteMatch? IRouteElement.FindMatchingRoute(string method, string path, List<string> allowedMethods)
    {
        if (MatchPath(path) is not { } slugValues)
            return null;
        if (AcceptsMethod(method))
            return new RouteMatch(this, slugValues);

        allowedMethods.AddRange(AllowedMethods());
        return null;
    }

    internal void ApplyGroup(string prefix, IEnumerable<Type> groupMiddlewares, IReadOnlyDictionary<string, object?> groupExtras)
    {
        Path = JoinPaths(prefix, Path);
        pattern = null;
        middlewares.AddRange(groupMiddlewares);
        foreach (var (name, value) in groupExtras)
            extras[name] = value;
    }

    internal static string JoinPaths(params IEnumerable<string> parts) =>
        "/" + string.Join('/', parts.SelectMany(part => part.Split('/', StringSplitOptions.RemoveEmptyEntries)));

    async Task<Response> CallWithDependencies(Request request, Injector injector)
    {
        var method = Callback.Method;
        var parameters = method.GetParameters();
        var arguments = injector.GetDependencies(method, await GivenValues(parameters, request), method.DeclaringType);

        var received = arguments.FirstOrDefault() as Request ?? request;
        var slugObjects = new Dictionary<string, object?>(request.SlugValues.ToDictionary(slug => slug.Key, slug => (object?)slug.Value));
        foreach (var (parameter, argument) in parameters.Zip(arguments))
            slugObjects[parameter.Name!] = argument;
        received.SlugObjects = slugObjects;

        var target = Callback.Target is WebApi api ? injector.Instanciate(api.GetType()) : Callback.Target;
        var result = method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);

        return ToResponse(await Unwrap(result, method.ReturnType));
    }

    static async Task<object?[]> GivenValues(ParameterInfo[] parameters, Request request)
    {
        if (parameters.Length == 0)
            return [];

        var slugs = request.SlugValues.ToArray();
        var given = new object?[1 + slugs.Length];
        given[0] = await ToRequestParameter(parameters[0].ParameterType, request);

        for (var index = 0; index < slugs.Length; index++)
            given[index + 1] = index + 1 < parameters.Length
                ? await ToSlugParameter(parameters[index + 1], slugs[index].Key, slugs[index].Value)
                : slugs[index].Value;

        return given;
    }

    static async ValueTask<Request> ToRequestParameter(Type type, Request request)
    {
        var isRequestSubclass = type != typeof(Request) && typeof(Request).IsAssignableFrom(type);
        if (!isRequestSubclass)
            return request;

        var rebuilt = Request.FromRequest(type, request);
        await rebuilt.AssertValidAsync();
        return rebuilt;
    }

    static async ValueTask<object?> ToSlugParameter(ParameterInfo parameter, string slug, string value)
    {
        var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
        if (type == typeof(string) || type == typeof(object))
            return value;
        if (typeof(Model).IsAssignableFrom(type))
            return await ToModelParameter(type, slug, value);

        var converter = TypeDescriptor.GetConverter(type);
        if (!converter.CanConvertFrom(typeof(string)))
            throw new InvalidOperationException($"Slug [{slug}] cannot be given to parameter [{parameter.Name}]: no conversion from a string to [{type.Name}]");

        try
        {
            return converter.ConvertFromInvariantString(value);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or NotSupportedException)
        {
            throw new ResponseException($"Slug [{slug}] holds [{value}], which is not a valid [{type.Name}]", Response.NotFound());
        }
    }

    static async ValueTask<Model> ToModelParameter(Type type, string slug, string value)
    {
        Model? found;
        try
        {
            found = await Model.FindByKeyCore(true, type, value, null, default);
        }
        catch (FormatException)
        {
            found = null;
        }

        return found ?? throw new ResponseException($"No [{type.Name}] has the key [{value}] given by slug [{slug}]", Response.NotFound("Resource not found"));
    }

    static async Task<object?> Unwrap(object? result, Type returnType)
    {
        if (result is null)
            return null;

        var isValueTask = returnType == typeof(ValueTask) || (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(ValueTask<>));
        if (isValueTask)
            result = returnType.GetMethod(nameof(ValueTask.AsTask))!.Invoke(result, null)!;
        if (result is not Task task)
            return result;

        await task;
        return returnType.IsGenericType ? task.GetType().GetProperty(nameof(Task<object>.Result))!.GetValue(task) : null;
    }

    static Response ToResponse(object? value) => value switch
    {
        Response response => response,
        null => new Response(),
        _ => Response.Json(value),
    };

    static string FormatSlugValue(object? value) => value switch
    {
        null => "",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    [GeneratedRegex(@"\{[^/]+?\}")]
    private static partial Regex SlugPart();

    [GeneratedRegex("(?:%(?!2[fF]|25)[0-9a-fA-F]{2})+")]
    private static partial Regex EncodedRun();

    sealed class PathPattern(Regex regex, string[] names, HashSet<string> untyped)
    {
        // A slug may hold any regular expression: one backtracking without end must not hold the request
        static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);

        public static PathPattern From(string path)
        {
            var names = new List<string>();
            var untyped = new HashSet<string>();
            var parts = new List<string>();

            foreach (var part in path.Split('/'))
            {
                if (part.Length < 3 || part[0] != '{' || part[^1] != '}')
                {
                    parts.Add(Regex.Escape(part));
                    continue;
                }

                var slug = part[1..^1];
                var separator = slug.IndexOf(':');
                var name = separator < 0 ? slug : slug[(separator + 1)..];
                var expression = separator < 0 ? "[^/]+" : SlugFormats.GetValueOrDefault(slug[..separator]) ?? slug[..separator];

                if (separator < 0)
                    untyped.Add(name);

                parts.Add($"(?<slug{names.Count}>{expression})");
                names.Add(name);
            }

            return new PathPattern(new Regex($"^{string.Join('/', parts)}$", RegexOptions.CultureInvariant, MatchTimeout), [.. names], untyped);
        }

        public IReadOnlyDictionary<string, string>? Match(string requestPath)
        {
            Match match;
            try
            {
                match = regex.Match(requestPath) is { Success: true } exact ? exact : regex.Match($"{requestPath}/");
            }
            catch (RegexMatchTimeoutException)
            {
                Logger.Instance.LogWarning("The pattern of a route timed out on {Path}, read as no match", requestPath);
                return null;
            }

            if (!match.Success)
                return null;

            var values = new Dictionary<string, string>();
            for (var index = 0; index < names.Length; index++)
            {
                var value = Uri.UnescapeDataString(match.Groups[$"slug{index}"].Value);
                if (untyped.Contains(names[index]) && value.Contains('/'))
                    return null;

                values[names[index]] = value;
            }

            return values;
        }
    }
}
