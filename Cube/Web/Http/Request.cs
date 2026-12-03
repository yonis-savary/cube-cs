using System.Text;
using System.Text.Json;
using Cube.Core.Exceptions;
using Cube.Helpers;
using Cube.Web.Http.Rules;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;

namespace Cube.Web.Http;

public class Request
{
    static readonly IReadOnlyDictionary<string, object?> NoValues = new Dictionary<string, object?>();
    static readonly IReadOnlyDictionary<string, string> NoStrings = new Dictionary<string, string>();

    IReadOnlyDictionary<string, string> headers = NoStrings;
    ValidationReturn? validation;

    public Request(
        string method = "GET",
        string path = "/",
        IReadOnlyDictionary<string, object?>? query = null,
        IReadOnlyDictionary<string, object?>? post = null,
        IReadOnlyDictionary<string, string>? headers = null,
        string body = "",
        string? ip = null,
        IReadOnlyDictionary<string, string>? cookies = null)
    {
        var queryStart = path.IndexOf('?');
        var parsedQuery = queryStart < 0 ? NoValues : ParseQueryString(path[(queryStart + 1)..]);

        Method = method.ToUpperInvariant();
        Path = NormalizePath(queryStart < 0 ? path : path[..queryStart]);
        Query = Normalize(Merge(parsedQuery, query ?? NoValues));
        Post = Normalize(post ?? NoValues);
        this.headers = new Dictionary<string, string>(headers ?? NoStrings, StringComparer.OrdinalIgnoreCase);
        Body = body;
        Ip = ip;
        Cookies = cookies ?? NoStrings;

        var decodesJsonBody = IsJson && body != "" && Post.Count == 0;
        if (decodesJsonBody && GetJson() is IReadOnlyDictionary<string, object?> decoded)
            Post = decoded;
    }

    public string Method { get; private set; }

    public string Path { get; private set; }

    public IReadOnlyDictionary<string, object?> Query { get; private set; }

    public IReadOnlyDictionary<string, object?> Post { get; private set; }

    public IReadOnlyDictionary<string, string> Headers => headers;

    public string Body { get; private set; }

    public string? Ip { get; private set; }

    public IReadOnlyDictionary<string, string> Cookies { get; private set; }

    public Route? Route { get; internal set; }

    public IReadOnlyDictionary<string, string> SlugValues { get; internal set; } = NoStrings;

    public IReadOnlyDictionary<string, object?> SlugObjects { get; internal set; } = NoValues;

    public bool IsJson => IsJsonContentType(GetHeader("Content-Type") ?? "");

    public static async Task<Request> FromHttpContext(HttpContext context)
    {
        var http = context.Request;
        var target = context.Features.Get<IHttpRequestFeature>()?.RawTarget is { } raw && raw.StartsWith('/')
            ? raw
            : $"{http.PathBase}{http.Path}{http.QueryString}";

        var isMultipart = http.HasFormContentType && http.ContentType!.Contains("multipart/", StringComparison.OrdinalIgnoreCase);
        var post = isMultipart ? FromForm(await http.ReadFormAsync(context.RequestAborted)) : null;
        var body = isMultipart ? "" : await new StreamReader(http.Body, Encoding.UTF8).ReadToEndAsync(context.RequestAborted);

        var isFormEncoded = http.HasFormContentType && !isMultipart;
        if (isFormEncoded)
            post = ParseQueryString(body);

        return new Request(
            http.Method,
            target,
            post: post,
            headers: http.Headers.ToDictionary(header => header.Key, header => header.Value.ToString()),
            body: body,
            ip: context.Connection.RemoteIpAddress?.ToString(),
            cookies: http.Cookies.ToDictionary(cookie => cookie.Key, cookie => cookie.Value));
    }

    public static TRequest FromRequest<TRequest>(Request source) where TRequest : Request, new() =>
        (TRequest)FromRequest(typeof(TRequest), source);

    public static Request FromRequest(Type requestType, Request source)
    {
        if (!typeof(Request).IsAssignableFrom(requestType))
            throw new ArgumentException($"[{requestType.FullName}] does not extend [{typeof(Request).FullName}]");

        var request = (Request)(Activator.CreateInstance(requestType)
            ?? throw new InvalidOperationException($"Cannot build [{requestType.FullName}]: it needs a public parameterless constructor"));

        request.Method = source.Method;
        request.Path = source.Path;
        request.Query = source.Query;
        request.Post = source.Post;
        request.headers = source.headers;
        request.Body = source.Body;
        request.Ip = source.Ip;
        request.Cookies = source.Cookies;
        request.Route = source.Route;
        request.SlugValues = source.SlugValues;
        return request;
    }

    public static bool IsJsonContentType(string contentType)
    {
        var mediaType = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        return mediaType == "application/json" || (mediaType.StartsWith("application/") && mediaType.EndsWith("+json"));
    }

    public string? GetHeader(string name, string? @default = null) => headers.GetValueOrDefault(name) ?? @default;

    public object? GetJson()
    {
        try
        {
            return JsonHelpers.Parse(Body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public IReadOnlyDictionary<string, object?> All(bool queryGotPriority = true) =>
        queryGotPriority ? Merge(Post, Query) : Merge(Query, Post);

    public object? GetParam(string name, object? @default = null) => All().GetValueOrDefault(name) ?? @default;

    public IReadOnlyDictionary<string, object?> GetParams(IEnumerable<string> keys, IReadOnlyDictionary<string, object?>? @default = null)
    {
        var all = All();
        return keys.ToDictionary(key => key, key => all.GetValueOrDefault(key) ?? @default?.GetValueOrDefault(key));
    }

    public object? GetSlugObject(string name, object? @default = null) => SlugObjects.GetValueOrDefault(name) ?? @default;

    public virtual Rule? GetRules() => null;

    public virtual RequestSource GetValidatedSource() => RequestSource.Merged;

    public ValidationReturn Validate() => validation ??= GetRule().Validate(GetValidatedInput(), "request");

    public bool IsValid() => Validate().IsValid;

    public void AssertValid()
    {
        if (!IsValid())
            throw new ResponseException($"Invalid request for {GetType().Name}", Response.UnprocessableContent(Validate().ToErrors()));
    }

    public object? Validated() => Validate().Result;

    public object? Validated(string key)
    {
        var result = Validated();
        if (result is not IReadOnlyDictionary<string, object?> values)
            throw new ArgumentException($"[{key}] key does not exist in validated values: the request validates a [{result?.GetType().Name ?? "null"}], not an object");

        if (values.TryGetValue(key, out var value))
            return value;
        if (GetRule() is ObjectParam rules && rules.Rules.ContainsKey(key))
            return null;

        throw new ArgumentException($"[{key}] key does not exist in validated values, nor in the rules of [{GetType().Name}]");
    }

    public T? Validated<T>(string key) => Validated(key) switch
    {
        null => default,
        T value => value,
        var other => throw new InvalidCastException($"Validated value [{key}] is a [{other.GetType().Name}], not a [{typeof(T).Name}]"),
    };

    public IReadOnlyDictionary<string, object?> Only(IEnumerable<string> keys, bool validated = true)
    {
        var source = validated ? Validated() as IReadOnlyDictionary<string, object?> ?? NoValues : All();
        return keys.Where(source.ContainsKey).ToDictionary(key => key, key => source[key]);
    }

    Rule GetRule() => GetRules() ?? new AnyParam();

    object? GetValidatedInput() => GetValidatedSource() switch
    {
        RequestSource.Merged => All(),
        RequestSource.Body => IsJson && Body != "" ? GetJson() : Post,
        RequestSource.RawBody => Body,
        _ => throw new InvalidOperationException($"Unknown request source [{GetValidatedSource()}]"),
    };

    static string NormalizePath(string path)
    {
        var trimmed = path.TrimEnd('/');
        return trimmed == "" ? "/" : trimmed;
    }

    static IReadOnlyDictionary<string, object?> Merge(IReadOnlyDictionary<string, object?> lower, IReadOnlyDictionary<string, object?> higher)
    {
        var merged = new Dictionary<string, object?>(lower);
        foreach (var (key, value) in higher)
            merged[key] = value;

        return merged;
    }

    static IReadOnlyDictionary<string, object?> ParseQueryString(string query) =>
        QueryHelpers.ParseQuery(query).ToDictionary(
            parameter => parameter.Key.EndsWith("[]") ? parameter.Key[..^2] : parameter.Key,
            parameter => parameter.Key.EndsWith("[]") || parameter.Value.Count > 1
                ? (object?)parameter.Value.Select(value => (object?)value).ToList()
                : parameter.Value.ToString());

    static IReadOnlyDictionary<string, object?> FromForm(IFormCollection form) =>
        form.ToDictionary(
            field => field.Key.EndsWith("[]") ? field.Key[..^2] : field.Key,
            field => field.Key.EndsWith("[]") || field.Value.Count > 1
                ? (object?)field.Value.Select(value => (object?)value).ToList()
                : field.Value.ToString());

    static IReadOnlyDictionary<string, object?> Normalize(IReadOnlyDictionary<string, object?> values) =>
        values.ToDictionary(entry => entry.Key, entry => ToScalar(entry.Value));

    static object? ToScalar(object? value) => value switch
    {
        string text => text.ToLowerInvariant() switch
        {
            "null" => null,
            "false" or "off" => false,
            "true" or "on" => true,
            _ => text,
        },
        _ => value,
    };
}
