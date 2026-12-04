using System.Text;

namespace Cube.Web.Http.Client;

public sealed class HttpFetchResponse(int status, IReadOnlyDictionary<string, string> headers, byte[] body, Uri url)
{
    public int Status { get; } = status;

    public IReadOnlyDictionary<string, string> Headers { get; } = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);

    public byte[] Body { get; } = body;

    public Uri Url { get; } = url;

    public bool IsOk => Status / 100 == 2;

    public string Text => Encoding.UTF8.GetString(Body);

    public string? GetHeader(string name) => Headers.GetValueOrDefault(name);
}
