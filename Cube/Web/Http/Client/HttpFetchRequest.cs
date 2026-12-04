namespace Cube.Web.Http.Client;

public sealed class HttpFetchRequest(string method, Uri url, IReadOnlyDictionary<string, string>? headers = null, byte[]? body = null)
{
    public string Method { get; } = method.ToUpperInvariant();

    public Uri Url { get; } = url;

    public IReadOnlyDictionary<string, string> Headers { get; } = new Dictionary<string, string>(headers ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);

    public byte[]? Body { get; } = body;
}
