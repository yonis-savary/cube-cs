using System.Net;
using System.Text;
using System.Text.Json;
using Cube.Core.Exceptions;
using Cube.Helpers;
using Cube.Web.Http.Rules;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace Cube.Web.Http;

public class Request
{
    static readonly IReadOnlyDictionary<string, object?> NoValues = new Dictionary<string, object?>();
    static readonly IReadOnlyDictionary<string, string> NoStrings = new Dictionary<string, string>();
    static readonly IReadOnlyList<Upload> NoUploads = [];

    IReadOnlyDictionary<string, string> headers = NoStrings;
    ValidationReturn? validation;
    ValidationReturn? queryValidation;
    PendingBody? pendingBody;
    byte[] rawBody = [];
    string? body;
    IReadOnlyDictionary<string, object?>? post;
    IReadOnlyList<Upload> uploads = NoUploads;

    public Request(
        string method = "GET",
        string path = "/",
        IReadOnlyDictionary<string, object?>? query = null,
        IReadOnlyDictionary<string, object?>? post = null,
        IReadOnlyDictionary<string, string>? headers = null,
        string body = "",
        string? ip = null,
        IReadOnlyDictionary<string, string>? cookies = null,
        IEnumerable<Upload>? uploads = null,
        string scheme = "http",
        byte[]? rawBody = null)
    {
        var queryStart = path.IndexOf('?');
        var parsedQuery = queryStart < 0 ? NoValues : ParseQueryString(path[(queryStart + 1)..]);

        Method = method.ToUpperInvariant();
        Path = NormalizePath(queryStart < 0 ? path : path[..queryStart]);
        Query = Merge(parsedQuery, query ?? NoValues);
        this.post = post is { Count: > 0 } ? new Dictionary<string, object?>(post) : null;
        this.headers = new Dictionary<string, string>(headers ?? NoStrings, StringComparer.OrdinalIgnoreCase);
        this.body = body;
        this.rawBody = rawBody ?? Encoding.UTF8.GetBytes(body);
        Ip = ip;
        Cookies = cookies ?? NoStrings;
        this.uploads = [.. uploads ?? NoUploads];
        Scheme = scheme.ToLowerInvariant();
    }

    public string Method { get; private set; }

    public string Path { get; private set; }

    public IReadOnlyDictionary<string, object?> Query { get; private set; }

    public IReadOnlyDictionary<string, object?> Post => post ??= DecodePost();

    public IReadOnlyDictionary<string, string> Headers => headers;

    public string Body => body ??= Encoding.UTF8.GetString(RawBody);

    public byte[] RawBody => pendingBody is null ? rawBody : throw BodyNotLoaded();

    public bool IsBodyLoaded => pendingBody is null;

    public string? Ip { get; private set; }

    public IReadOnlyDictionary<string, string> Cookies { get; private set; }

    public IReadOnlyList<Upload> Uploads => pendingBody is null ? uploads : throw BodyNotLoaded();

    public string Scheme { get; private set; }

    public bool IsSecure => Scheme == "https"
        || (Ip is { } address
            && RouterConfiguration.Resolve().IsTrustedProxy(address)
            && string.Equals(GetHeader("X-Forwarded-Proto"), "https", StringComparison.OrdinalIgnoreCase));

    public Route? Route { get; internal set; }

    public IReadOnlyDictionary<string, string> SlugValues { get; internal set; } = NoStrings;

    public IReadOnlyDictionary<string, object?> SlugObjects { get; internal set; } = NoValues;

    public bool IsJson => IsJsonContentType(GetHeader("Content-Type") ?? "");

    public static Task<Request> FromHttpContext(HttpContext context)
    {
        var http = context.Request;
        var target = context.Features.Get<IHttpRequestFeature>()?.RawTarget is { } raw && raw.StartsWith('/')
            ? raw
            : $"{http.PathBase}{http.Path}{http.QueryString}";

        var request = new Request(
            http.Method,
            target,
            headers: http.Headers.ToDictionary(header => header.Key, header => header.Value.ToString()),
            ip: ToClientAddress(context.Connection.RemoteIpAddress),
            cookies: http.Cookies.ToDictionary(cookie => cookie.Key, cookie => cookie.Value),
            scheme: http.Scheme);
        request.body = null;
        request.pendingBody = new PendingBody(maxBodySize => ReadBody(context, maxBodySize));
        return Task.FromResult(request);
    }

    public async Task LoadBodyAsync(long? maxBodySize = null)
    {
        if (pendingBody is not { } pending)
            return;

        var loaded = await pending.Read(maxBodySize ?? RouterConfiguration.Resolve().MaxBodySize);
        rawBody = loaded.RawBody;
        post = loaded.Post;
        uploads = loaded.Uploads;
        pendingBody = null;
    }

    static async Task<LoadedBody> ReadBody(HttpContext context, long maxBodySize)
    {
        var http = context.Request;
        if (http.ContentLength > maxBodySize)
            throw TooLarge(maxBodySize);
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = maxBodySize;

        try
        {
            var isMultipart = http.HasFormContentType && http.ContentType!.Contains("multipart/", StringComparison.OrdinalIgnoreCase);
            if (isMultipart)
            {
                var form = await http.ReadFormAsync(context.RequestAborted);
                return new LoadedBody([], FromForm(form), await UploadsOf(form, context.RequestAborted));
            }

            using var bodyBytes = new MemoryStream();
            await http.Body.CopyToAsync(bodyBytes, context.RequestAborted);
            var rawBody = bodyBytes.ToArray();
            var post = http.HasFormContentType ? ParseQueryString(Encoding.UTF8.GetString(rawBody)) : null;
            return new LoadedBody(rawBody, post, NoUploads);
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException exception) when (exception.StatusCode == StatusCode.ContentTooLarge)
        {
            throw TooLarge(maxBodySize);
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException exception)
        {
            throw new ResponseException(Response.Text(exception.Message, exception.StatusCode));
        }
        // A malformed multipart body, or one over the form limits (value count, key length...)
        catch (InvalidDataException)
        {
            throw Malformed();
        }
        // A truncated multipart part: the multipart reader throws it, unlike a disk or connection failure
        catch (IOException exception) when (exception.Source == typeof(MultipartReader).Assembly.GetName().Name)
        {
            throw Malformed();
        }
    }

    static ResponseException Malformed() =>
        new(Response.Text("The request body is malformed", StatusCode.BadRequest));

    static ResponseException TooLarge(long maxBodySize) =>
        new(Response.Text($"The request body exceeds the limit of {maxBodySize} bytes", StatusCode.ContentTooLarge));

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
        request.post = source.post;
        request.headers = source.headers;
        request.body = source.body;
        request.rawBody = source.rawBody;
        request.pendingBody = source.pendingBody;
        request.Ip = source.Ip;
        request.Cookies = source.Cookies;
        request.uploads = source.uploads;
        request.Scheme = source.Scheme;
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

    public Upload? GetUpload(string inputName) => Uploads.FirstOrDefault(upload => upload.InputName == inputName);

    public IReadOnlyList<Upload> GetUploads(string inputName) => [.. Uploads.Where(upload => upload.InputName == inputName)];

    public string? GetClientIp(RouterConfiguration? configuration = null)
    {
        configuration ??= RouterConfiguration.Resolve();

        // Each proxy appends the address it received from: read from the right, only while a trusted proxy wrote the entry
        var client = Ip;
        foreach (var hop in (GetHeader("X-Forwarded-For") ?? "").Split(',').Reverse())
        {
            if (client is null || !configuration.IsTrustedProxy(client))
                break;
            if (!IPAddress.TryParse(hop.Trim(), out var address))
                break;

            client = ToClientAddress(address);
        }

        return client;
    }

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

    public virtual ObjectParam? GetQueryRules() => null;

    public ValidationReturn Validate() => validation ??= GetRule().Validate(GetValidatedInput(), "request");

    public async Task<ValidationReturn> ValidateAsync() => validation ??= await GetRule().ValidateAsync(GetValidatedInput(), "request");

    public ValidationReturn ValidateQuery() => queryValidation ??= GetQueryRule().Validate(Query, "query");

    public async Task<ValidationReturn> ValidateQueryAsync() => queryValidation ??= await GetQueryRule().ValidateAsync(Query, "query");

    public bool IsValid() => Validate().IsValid && ValidateQuery().IsValid;

    public void AssertValid() => AssertValid(Validate(), ValidateQuery());

    public async Task AssertValidAsync() => AssertValid(await ValidateAsync(), await ValidateQueryAsync());

    void AssertValid(ValidationReturn validation, ValidationReturn queryValidation)
    {
        if (validation.IsValid && queryValidation.IsValid)
            return;

        var errors = new ValidationReturn();
        foreach (var source in new[] { validation, queryValidation })
        {
            foreach (var message in source.Messages)
                errors.AddError(message);
            foreach (var (key, child) in source.Children)
                errors.AddChildErrors(key, child);
        }

        throw new ResponseException($"Invalid request for {GetType().Name}", Response.UnprocessableContent(errors.ToErrors()));
    }

    public object? ValidatedQuery(string key)
    {
        var values = (IReadOnlyDictionary<string, object?>)ValidateQuery().Result!;
        if (values.TryGetValue(key, out var value))
            return value;
        if (GetQueryRules()?.Rules.ContainsKey(key) == true)
            return null;

        throw new ArgumentException($"[{key}] key does not exist in the validated query, nor in the query rules of [{GetType().Name}]");
    }

    public T? ValidatedQuery<T>(string key) => ValidatedQuery(key) switch
    {
        null => default,
        T value => value,
        var other => throw new InvalidCastException($"Validated query value [{key}] is a [{other.GetType().Name}], not a [{typeof(T).Name}]"),
    };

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

    Rule GetQueryRule() => (Rule?)GetQueryRules() ?? new AnyParam();

    object? GetValidatedInput() => GetValidatedSource() switch
    {
        RequestSource.Merged => Merge(All(), GetShapedUploads()),
        RequestSource.Body => GetBodyWithUploads(),
        RequestSource.RawBody => GetRule() is UploadRule ? RawBody : Body,
        _ => throw new InvalidOperationException($"Unknown request source [{GetValidatedSource()}]"),
    };

    object? GetBodyWithUploads()
    {
        var body = IsJson && Body != "" ? GetJson() : Post;
        return body is IReadOnlyDictionary<string, object?> values ? Merge(values, GetShapedUploads()) : body;
    }

    IReadOnlyDictionary<string, object?> GetShapedUploads()
    {
        var rules = GetRule() is ObjectParam objectRule ? objectRule.Rules : new Dictionary<string, Rule>();
        return Uploads
            .GroupBy(upload => upload.InputName)
            .ToDictionary(
                group => group.Key,
                group => rules.GetValueOrDefault(group.Key) is ArrayParam || group.Count() > 1 ? (object?)group.ToList() : group.First());
    }

    IReadOnlyDictionary<string, object?> DecodePost()
    {
        if (!IsJson || Body == "")
            return NoValues;

        return GetJson() as IReadOnlyDictionary<string, object?> ?? NoValues;
    }

    InvalidOperationException BodyNotLoaded() =>
        new($"The body of [{Method} {Path}] is not read yet: await LoadBodyAsync() first, as the router does once a route matches");

    static async Task<IReadOnlyList<Upload>> UploadsOf(IFormCollection form, CancellationToken cancellation)
    {
        var uploads = new List<Upload>();

        // A form sends its empty file inputs too: none of them is an upload
        foreach (var file in form.Files.Where(file => file.Length > 0 || file.FileName != ""))
            uploads.Add(await Upload.FromFormFile(file, cancellation: cancellation));

        return uploads;
    }

    static string? ToClientAddress(IPAddress? address) =>
        address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4().ToString() : address?.ToString();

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

    static IReadOnlyDictionary<string, object?> ParseQueryString(string query) => GroupFields(QueryHelpers.ParseQuery(query));

    static IReadOnlyDictionary<string, object?> FromForm(IFormCollection form) => GroupFields(form);

    static IReadOnlyDictionary<string, object?> GroupFields(IEnumerable<KeyValuePair<string, StringValues>> fields) =>
        fields
            .GroupBy(field => field.Key.EndsWith("[]") ? field.Key[..^2] : field.Key)
            .ToDictionary(
                group => group.Key,
                group => group.Any(field => field.Key.EndsWith("[]")) || group.Sum(field => field.Value.Count) > 1
                    ? (object?)group.SelectMany(field => field.Value).Select(value => (object?)value).ToList()
                    : group.Single().Value.ToString());

    sealed record LoadedBody(byte[] RawBody, IReadOnlyDictionary<string, object?>? Post, IReadOnlyList<Upload> Uploads);

    // Shared by the typed copies of a request: the HTTP body stream can only be read once
    sealed class PendingBody(Func<long, Task<LoadedBody>> read)
    {
        readonly Lock readLock = new();
        Task<LoadedBody>? reading;

        public Task<LoadedBody> Read(long maxBodySize)
        {
            lock (readLock)
                return reading ??= read(maxBodySize);
        }
    }
}
