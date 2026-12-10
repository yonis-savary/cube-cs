using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cube.Data;
using Cube.Data.Models;
using Cube.Helpers;
using Microsoft.AspNetCore.Http;

namespace Cube.Web.Http;

public sealed partial class Response
{
    internal static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new ModelJsonConverter(), new DateTimeJsonConverter() } };

    readonly Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
    readonly List<ResponseCookie> cookies = [];
    bool corsDefined;

    public Response(int status = StatusCode.NoContent, string? body = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        Status = status;
        Body = body ?? "";
        WithHeaders(headers ?? new Dictionary<string, string>());
    }

    public int Status { get; private set; }

    public string Body { get; }

    public IReadOnlyDictionary<string, string> Headers => headers;

    public IReadOnlyList<ResponseCookie> Cookies => cookies;

    public string? FilePath { get; private set; }

    public ByteRange? FileRange { get; private set; }

    // Content built in memory, sent as is: an archive, an image, anything that is not text
    public byte[]? Content { get; private init; }

    public bool IsOk => Status / 100 == 2;

    public static Response FromContent(int status, object? content = null) =>
        content is null or string
            ? new(status, (string?)content)
            : Json(content, status);

    public static Response Json(object? value, int status = StatusCode.Ok) =>
        new(status, JsonSerializer.Serialize(value, JsonOptions), new Dictionary<string, string> { ["Content-Type"] = "application/json" });

    public static Response Text(string value, int status = StatusCode.Ok) =>
        new(status, value, new Dictionary<string, string> { ["Content-Type"] = "text/plain; charset=utf-8" });

    public static Response Html(string value, int status = StatusCode.Ok) =>
        new(status, value, new Dictionary<string, string> { ["Content-Type"] = "text/html; charset=utf-8" });

    public static Response File(string path, int status = StatusCode.Ok, string? attachmentFile = null)
    {
        var response = new Response(status) { FilePath = Path.GetFullPath(path) }.WithFileValidators();
        if (attachmentFile is null)
            return response.WithHeaders(new Dictionary<string, string> { ["Content-Type"] = MimeTypes.FromFileName(path) });

        return response.WithHeaders(new Dictionary<string, string>
        {
            ["Content-Type"] = MimeTypes.Default,
            ["Content-Disposition"] = AttachmentDisposition(Path.GetFileName(attachmentFile)),
        });
    }

    public static Response Download(string path, int status = StatusCode.Ok, string? attachmentFile = null) =>
        File(path, status, attachmentFile ?? Path.GetFileName(path));

    public static Response Bytes(byte[] content, string contentType = MimeTypes.Default, string? attachmentFile = null, int status = StatusCode.Ok)
    {
        var response = new Response(status) { Content = content }
            .WithHeaders(new Dictionary<string, string> { ["Content-Type"] = contentType });

        return attachmentFile is null
            ? response
            : response.WithHeaders(new Dictionary<string, string> { ["Content-Disposition"] = AttachmentDisposition(Path.GetFileName(attachmentFile)) });
    }

    public static Response FromThrowable(Exception exception)
    {
        var message = EnvironmentHelpers.IsDebug()
            ? $"Internal Server Error\n\n{exception.GetType().FullName}: {exception.Message}\n{exception.StackTrace}"
            : "Internal Server Error";

        return Text(message, StatusCode.InternalServerError);
    }

    public static Response Ok(object? content = null) => FromContent(StatusCode.Ok, content);
    public static Response Created(object? content = null) => FromContent(StatusCode.Created, content);
    public static Response Accepted(object? content = null) => FromContent(StatusCode.Accepted, content);
    public static Response NonAuthoritativeInformation(object? content = null) => FromContent(StatusCode.NonAuthoritativeInformation, content);
    public static Response NoContent() => new();
    public static Response ResetContent(object? content = null) => FromContent(StatusCode.ResetContent, content);
    public static Response PartialContent(object? content = null) => FromContent(StatusCode.PartialContent, content);
    public static Response MultiStatus(object? content = null) => FromContent(StatusCode.MultiStatus, content);
    public static Response AlreadyReported(object? content = null) => FromContent(StatusCode.AlreadyReported, content);
    public static Response ImUsed(object? content = null) => FromContent(StatusCode.ImUsed, content);
    public static Response MultipleChoices(object? content = null) => FromContent(StatusCode.MultipleChoices, content);
    public static Response MovedPermanently(string location) => Redirect(StatusCode.MovedPermanently, location);
    public static Response Found(string location) => Redirect(StatusCode.Found, location);
    public static Response SeeOther(string location) => Redirect(StatusCode.SeeOther, location);
    public static Response NotModified() => new(StatusCode.NotModified);
    public static Response TemporaryRedirect(string location) => Redirect(StatusCode.TemporaryRedirect, location);
    public static Response PermanentRedirect(string location) => Redirect(StatusCode.PermanentRedirect, location);
    public static Response BadRequest(object? content = null) => FromContent(StatusCode.BadRequest, content);
    public static Response Unauthorized(object? content = null) => FromContent(StatusCode.Unauthorized, content);
    public static Response PaymentRequired(object? content = null) => FromContent(StatusCode.PaymentRequired, content);
    public static Response Forbidden(object? content = null) => FromContent(StatusCode.Forbidden, content);
    public static Response NotFound(object? content = null) => FromContent(StatusCode.NotFound, content);
    public static Response MethodNotAllowed(object? content = null) => FromContent(StatusCode.MethodNotAllowed, content);
    public static Response NotAcceptable(object? content = null) => FromContent(StatusCode.NotAcceptable, content);
    public static Response ProxyAuthenticationRequired(object? content = null) => FromContent(StatusCode.ProxyAuthenticationRequired, content);
    public static Response RequestTimeout(object? content = null) => FromContent(StatusCode.RequestTimeout, content);
    public static Response Conflict(object? content = null) => FromContent(StatusCode.Conflict, content);
    public static Response Gone(object? content = null) => FromContent(StatusCode.Gone, content);
    public static Response LengthRequired(object? content = null) => FromContent(StatusCode.LengthRequired, content);
    public static Response PreconditionFailed(object? content = null) => FromContent(StatusCode.PreconditionFailed, content);
    public static Response ContentTooLarge(object? content = null) => FromContent(StatusCode.ContentTooLarge, content);
    public static Response UriTooLong(object? content = null) => FromContent(StatusCode.UriTooLong, content);
    public static Response UnsupportedMediaType(object? content = null) => FromContent(StatusCode.UnsupportedMediaType, content);
    public static Response RangeNotSatisfiable(object? content = null) => FromContent(StatusCode.RangeNotSatisfiable, content);
    public static Response ExpectationFailed(object? content = null) => FromContent(StatusCode.ExpectationFailed, content);
    public static Response ImATeapot(object? content = null) => FromContent(StatusCode.ImATeapot, content);
    public static Response MisdirectedRequest(object? content = null) => FromContent(StatusCode.MisdirectedRequest, content);
    public static Response UnprocessableContent(object? content = null) => FromContent(StatusCode.UnprocessableContent, content);
    public static Response Locked(object? content = null) => FromContent(StatusCode.Locked, content);
    public static Response FailedDependency(object? content = null) => FromContent(StatusCode.FailedDependency, content);
    public static Response TooEarly(object? content = null) => FromContent(StatusCode.TooEarly, content);
    public static Response UpgradeRequired(object? content = null) => FromContent(StatusCode.UpgradeRequired, content);
    public static Response PreconditionRequired(object? content = null) => FromContent(StatusCode.PreconditionRequired, content);
    public static Response TooManyRequests(object? content = null) => FromContent(StatusCode.TooManyRequests, content);
    public static Response RequestHeaderFieldsTooLarge(object? content = null) => FromContent(StatusCode.RequestHeaderFieldsTooLarge, content);
    public static Response UnavailableForLegalReasons(object? content = null) => FromContent(StatusCode.UnavailableForLegalReasons, content);
    public static Response InternalServerError(object? content = null) => FromContent(StatusCode.InternalServerError, content);
    public static Response NotImplemented(object? content = null) => FromContent(StatusCode.NotImplemented, content);
    public static Response BadGateway(object? content = null) => FromContent(StatusCode.BadGateway, content);
    public static Response ServiceUnavailable(object? content = null) => FromContent(StatusCode.ServiceUnavailable, content);
    public static Response GatewayTimeout(object? content = null) => FromContent(StatusCode.GatewayTimeout, content);
    public static Response HttpVersionNotSupported(object? content = null) => FromContent(StatusCode.HttpVersionNotSupported, content);
    public static Response VariantAlsoNegotiates(object? content = null) => FromContent(StatusCode.VariantAlsoNegotiates, content);
    public static Response InsufficientStorage(object? content = null) => FromContent(StatusCode.InsufficientStorage, content);
    public static Response LoopDetected(object? content = null) => FromContent(StatusCode.LoopDetected, content);
    public static Response NotExtended(object? content = null) => FromContent(StatusCode.NotExtended, content);
    public static Response NetworkAuthenticationRequired(object? content = null) => FromContent(StatusCode.NetworkAuthenticationRequired, content);

    // RFC 6266: a quoted ASCII fallback for old clients, then the exact UTF-8 name
    static string AttachmentDisposition(string filename) =>
        $"attachment; filename=\"{NonAsciiOrQuote().Replace(filename, "_")}\"; filename*=UTF-8''{Uri.EscapeDataString(filename)}";

    [GeneratedRegex(@"[^\x20-\x7E]|[""\\]")]
    private static partial Regex NonAsciiOrQuote();

    Response WithFileValidators()
    {
        headers["Accept-Ranges"] = "bytes";
        var file = new FileInfo(FilePath!);
        if (!file.Exists)
            return this;

        var modified = file.LastWriteTimeUtc;
        headers["Last-Modified"] = modified.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        headers["ETag"] = $"\"{modified.Ticks:x}-{file.Length:x}\"";
        return this;
    }

    // RFC 9110 §14.2: only GET defines range handling, on a complete answer
    internal Response WithRequestedRange(Request request)
    {
        if (FilePath is null || Status != StatusCode.Ok || request.Method != "GET" || request.GetHeader("Range") is not { } header)
            return this;
        if (!IfRangeMatches(request.GetHeader("If-Range")))
            return this;

        var size = new FileInfo(FilePath).Length;
        if (ByteRange.Parse(header, size) is not { } range)
            return this;

        if (!range.IsSatisfiable)
        {
            Status = StatusCode.RangeNotSatisfiable;
            FilePath = null;
            headers.Remove("Content-Type");
            headers.Remove("Content-Disposition");
            headers["Content-Range"] = $"bytes */{size}";
            return this;
        }

        Status = StatusCode.PartialContent;
        FileRange = range;
        headers["Content-Range"] = $"bytes {range.Offset}-{range.Last}/{size}";
        return this;
    }

    // RFC 9110 §13.1.5: a strong entity tag, or a date equal to Last-Modified, else the whole file is sent
    bool IfRangeMatches(string? validator) =>
        validator is null || validator == GetHeader(validator.StartsWith('"') ? "ETag" : "Last-Modified");

    static Response Redirect(int status, string location) =>
        new Response(status).WithHeaders(new Dictionary<string, string> { ["Location"] = location });

    public string? GetHeader(string name) => headers.GetValueOrDefault(name);

    public Response WithHeaders(IReadOnlyDictionary<string, string> added)
    {
        foreach (var (name, value) in added)
            headers[name] = value;

        return this;
    }

    public Response WithDefaultHeaders(IReadOnlyDictionary<string, string> defaults)
    {
        foreach (var (name, value) in defaults)
            headers.TryAdd(name, value);

        return this;
    }

    public Response WithCookie(string name, string value, CookieOptions? options = null)
    {
        cookies.Add(new ResponseCookie(name, value, options ?? new CookieOptions()));
        return this;
    }

    public Response WithClientCaching(int timeToLive) =>
        WithHeaders(new Dictionary<string, string> { ["Cache-Control"] = $"max-age={timeToLive}" });

    public Response WithCorsHeaders(Request request, IEnumerable<string>? allowedMethods = null, CorsConfiguration? configuration = null)
    {
        configuration ??= CorsConfiguration.Resolve();
        corsDefined = true;

        // The answer depends on the Origin header: a cache must not serve it to another origin
        var dependsOnOrigin = !configuration.AllowsAnyOrigin && configuration.AllowedOrigins.Count > 0;
        if (dependsOnOrigin)
            headers["Vary"] = string.Join(", ", (GetHeader("Vary") ?? "")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Append("Origin")
                .Distinct(StringComparer.OrdinalIgnoreCase));

        if (configuration.GetAllowedOrigin(request.GetHeader("Origin")) is not { } origin)
            return this;

        var methods = allowedMethods?.ToArray() ?? [];
        WithHeaders(new Dictionary<string, string>
        {
            ["Access-Control-Allow-Origin"] = origin,
            ["Access-Control-Allow-Methods"] = methods.Length > 0 ? string.Join(", ", methods) : "*",
            ["Access-Control-Allow-Headers"] = configuration.AllowHeaders,
            ["Access-Control-Max-Age"] = configuration.MaxAge.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });

        if (configuration.AllowCredentials && !configuration.AllowsAnyOrigin)
            headers["Access-Control-Allow-Credentials"] = "true";

        return this;
    }

    public Response WithDefaultCorsHeaders(Request request) => corsDefined ? this : WithCorsHeaders(request);

    public async Task WriteTo(HttpResponse http, CancellationToken cancellation = default)
    {
        http.StatusCode = Status;
        foreach (var (name, value) in headers)
            http.Headers[name] = value;
        foreach (var cookie in cookies)
            http.Cookies.Append(cookie.Name, cookie.Value, cookie.Options);

        // RFC 9110: an informational, 204 or 304 response ends with its headers
        if (!CanHaveBody(Status))
            return;

        if (FilePath is not null)
            await SendFile(http, FilePath, cancellation);
        else if (Content is not null)
            await http.Body.WriteAsync(Content, cancellation);
        else if (Body != "")
            await http.Body.WriteAsync(Encoding.UTF8.GetBytes(Body), cancellation);
    }

    async Task SendFile(HttpResponse http, string path, CancellationToken cancellation)
    {
        var range = FileRange ?? new ByteRange(0, new FileInfo(path).Length);
        http.ContentLength = range.Length;
        if (HttpMethods.IsHead(http.HttpContext.Request.Method))
            return;

        await http.SendFileAsync(path, range.Offset, range.Length, cancellation);
    }

    static bool CanHaveBody(int status) =>
        status is >= 200 and not (StatusCode.NoContent or StatusCode.NotModified);
}
