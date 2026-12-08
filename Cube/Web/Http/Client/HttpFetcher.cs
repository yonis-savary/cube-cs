using System.Net;
using System.Net.Sockets;

namespace Cube.Web.Http.Client;

public class HttpFetcher : IDisposable
{
    static readonly int[] RedirectionStatuses = [301, 302, 303, 307, 308];

    readonly Lazy<HttpClient> client;

    public HttpFetcher() => client = new Lazy<HttpClient>(CreateClient);

    public virtual bool IsPublicOnly => false;

    public virtual TimeSpan Timeout => TimeSpan.FromSeconds(30);

    public virtual long MaxBodyBytes => 16 * 1024 * 1024;

    public virtual int MaxRedirections => 10;

    public virtual IReadOnlyList<string> CredentialHeaders => ["Authorization", "Cookie", "Proxy-Authorization"];

    public virtual bool FollowsHttpsToHttp => false;

    public virtual string UserAgent => "Mozilla/5.0 (compatible; cube-cs)";

    // Every request goes to the server listening on this socket, whatever the host of its URL
    public virtual string? UnixSocketPath => null;

    public static Uri? ResolveUrl(Uri baseUrl, string reference) =>
        Uri.TryCreate(baseUrl, reference.Trim(), out var resolved) && IsHttp(resolved) ? resolved : null;

    public Task<HttpFetchResult> Get(string url, IReadOnlyDictionary<string, string>? headers = null, CancellationToken cancellation = default) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            ? Send(new HttpFetchRequest("GET", parsed, headers), cancellation)
            : Task.FromResult(HttpFetchResult.Failed(HttpFetchFailure.InvalidUrl, $"[{url}] is not an absolute URL"));

    public async Task<HttpFetchResult> Send(HttpFetchRequest request, CancellationToken cancellation = default)
    {
        if (!IsHttp(request.Url))
            return HttpFetchResult.Failed(HttpFetchFailure.InvalidUrl, $"[{request.Url}] is not an http or https URL");
        if (request.Headers.Where(header => !IsHeaderSafe(header.Key) || !IsHeaderSafe(header.Value)).Select(header => header.Key).FirstOrDefault() is { } unsafeName)
            return HttpFetchResult.Failed(HttpFetchFailure.InvalidHeader, $"Header [{Uri.EscapeDataString(unsafeName)}] holds a line break or a NUL character in its name or value");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(Timeout);
        try
        {
            return HttpFetchResult.Succeeded(await Follow(request, timeout.Token));
        }
        catch (HttpFetchException exception)
        {
            return HttpFetchResult.Failed(exception.Failure, exception.Message);
        }
        catch (HttpRequestException exception) when (exception.InnerException is HttpFetchException refused)
        {
            return HttpFetchResult.Failed(refused.Failure, refused.Message);
        }
        catch (HttpRequestException exception)
        {
            return HttpFetchResult.Failed(HttpFetchFailure.Unreachable, $"Could not reach [{request.Url}]: {exception.Message}");
        }
        catch (IOException exception)
        {
            return HttpFetchResult.Failed(HttpFetchFailure.Unreachable, $"[{request.Url}] broke off: {exception.Message}");
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return HttpFetchResult.Failed(HttpFetchFailure.Timeout, $"[{request.Url}] did not answer within {Timeout.TotalSeconds}s");
        }
    }

    // A line break in a name or a value would end the header and let the caller write others, or a second request
    static bool IsHeaderSafe(string text) => text.IndexOfAny(['\r', '\n', '\0']) < 0;

    protected virtual bool HandleRedirection(HttpFetchRequest request, HttpFetchResponse response, Uri nextUrl, int followed) =>
        IsHttp(nextUrl) && followed < MaxRedirections && (FollowsHttpsToHttp || !IsDowngrade(request.Url, nextUrl));

    async Task<HttpFetchResponse> Follow(HttpFetchRequest request, CancellationToken cancellation)
    {
        for (var followed = 0; ; followed++)
        {
            var response = await Transmit(request, cancellation);
            if (Redirection(request, response) is not { } next || !HandleRedirection(request, response, next.Url, followed))
                return response;

            request = next;
        }
    }

    // As browsers do: 303 and a POST answered by 301 or 302 go on with a GET, and credentials stay with their origin
    HttpFetchRequest? Redirection(HttpFetchRequest request, HttpFetchResponse response)
    {
        if (!RedirectionStatuses.Contains(response.Status) || response.GetHeader("Location") is not { } location)
            return null;
        if (!Uri.TryCreate(request.Url, location.Trim(), out var next))
            return null;

        var becomesGet = (response.Status == 303 && request.Method != "HEAD") || (response.Status is 301 or 302 && request.Method == "POST");
        var sameOrigin = Uri.Compare(request.Url, next, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
        var headers = request.Headers.Where(header => sameOrigin || !CredentialHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase));

        return new HttpFetchRequest(becomesGet ? "GET" : request.Method, next, headers.ToDictionary(), becomesGet ? null : request.Body);
    }

    async Task<HttpFetchResponse> Transmit(HttpFetchRequest request, CancellationToken cancellation)
    {
        var response = HttpMocks.HasInstance && HttpMocks.Instance.Mocks(GetType())
            ? await HttpMocks.Instance.Answer(GetType(), request)
            : await TransmitOverNetwork(request, cancellation);

        return response.Body.LongLength > MaxBodyBytes ? throw TooLarge(request.Url) : response;
    }

    async Task<HttpFetchResponse> TransmitOverNetwork(HttpFetchRequest request, CancellationToken cancellation)
    {
        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
        if (request.Body is { } body)
            message.Content = new ByteArrayContent(body);

        foreach (var (name, value) in request.Headers.Append(new("User-Agent", UserAgent)).DistinctBy(header => header.Key.ToLowerInvariant()))
        {
            if (!message.Headers.TryAddWithoutValidation(name, value))
                message.Content?.Headers.TryAddWithoutValidation(name, value);
        }

        using var response = await client.Value.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (response.Content.Headers.ContentLength > MaxBodyBytes)
            throw TooLarge(request.Url);

        var headers = response.Headers.Concat(response.Content.Headers).ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);
        return new HttpFetchResponse((int)response.StatusCode, headers, await ReadBody(response.Content, request.Url, cancellation), request.Url);
    }

    // Counted on the bytes received: Content-Length may lie or be missing
    async Task<byte[]> ReadBody(HttpContent content, Uri url, CancellationToken cancellation)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellation);
        using var body = new MemoryStream();
        var buffer = new byte[16 * 1024];

        int read;
        while ((read = await stream.ReadAsync(buffer, cancellation)) > 0)
        {
            body.Write(buffer, 0, read);
            if (body.Length > MaxBodyBytes)
                throw TooLarge(url);
        }

        return body.ToArray();
    }

    HttpFetchException TooLarge(Uri url) =>
        new(HttpFetchFailure.TooLarge, $"[{url}] answered more than {MaxBodyBytes} bytes");

    // Decompression off: a small compressed body must not expand past MaxBodyBytes
    HttpClient CreateClient() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        UseCookies = false,
        UseProxy = !IsPublicOnly && UnixSocketPath is null,
        ConnectCallback = UnixSocketPath is { } socketPath ? (_, cancellation) => ConnectToUnixSocket(socketPath, cancellation)
            : IsPublicOnly ? ConnectToPublicAddresses
            : null,
    })
    {
        Timeout = System.Threading.Timeout.InfiniteTimeSpan,
    };

    // Connecting to the very addresses checked, at every connection: a second DNS answer cannot lead elsewhere
    static async ValueTask<Stream> ConnectToPublicAddresses(SocketsHttpConnectionContext context, CancellationToken cancellation)
    {
        var host = context.DnsEndPoint.Host.Trim('[', ']');
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancellation);
        if (!addresses.All(IpAddresses.IsPublic))
            throw new HttpFetchException(HttpFetchFailure.NonPublicAddress, $"Refused to reach [{host}]: it resolves to an address that is not public");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellation);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    static async ValueTask<Stream> ConnectToUnixSocket(string path, CancellationToken cancellation)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancellation);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    static bool IsHttp(Uri url) => url.IsAbsoluteUri && url.Scheme is "http" or "https";

    static bool IsDowngrade(Uri from, Uri to) => from.Scheme == "https" && to.Scheme == "http";

    public void Dispose()
    {
        if (client.IsValueCreated)
            client.Value.Dispose();
        GC.SuppressFinalize(this);
    }
}
