using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cube.Cli;

public static class JsonDocuments
{
    public static (JsonNode? Document, string? Error) Read(string location, IReadOnlyList<string> headers, bool acceptsInlineJson = false, HttpClient? client = null)
    {
        var isUrl = location.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || location.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var isFile = !isUrl && File.Exists(location);
        var isInline = !isUrl && !isFile && acceptsInlineJson && IsJson(location);

        if (!isUrl && !isFile && !isInline)
        {
            return (null, acceptsInlineJson
                ? $"[{location}] is neither a file, an http(s) URL nor a valid JSON text"
                : $"No file at [{location}]: give the path of a JSON document, or its http(s) URL");
        }

        if (!isUrl && headers.Count > 0)
            return (null, "--header only applies when the document is fetched from a URL");
        if (headers.FirstOrDefault(header => !header.Contains(':')) is { } malformed)
            return (null, $"Header [{malformed}] is not of the form \"Name: value\"");

        string content;
        if (isUrl)
        {
            var (body, error) = Fetch(location, headers, client ?? new HttpClient());
            if (error is not null)
                return (null, error);
            content = body!;
        }
        else
        {
            content = isInline ? location : File.ReadAllText(location);
        }

        JsonNode? document;
        try
        {
            document = JsonNode.Parse(content);
        }
        catch (JsonException exception)
        {
            return (null, $"{location} is not a valid JSON document: {exception.Message}");
        }

        return document is JsonObject or JsonArray
            ? (document, null)
            : (null, $"{location} holds a JSON scalar: expected an object or a list");
    }

    static (string? Body, string? Error) Fetch(string url, IReadOnlyList<string> headers, HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var header in headers)
        {
            var separator = header.IndexOf(':');
            request.Headers.TryAddWithoutValidation(header[..separator].Trim(), header[(separator + 1)..].Trim());
        }

        using var response = client.Send(request);
        return response.IsSuccessStatusCode
            ? (response.Content.ReadAsStringAsync().GetAwaiter().GetResult(), null)
            : (null, $"Could not fetch {url}: the server answered {(int)response.StatusCode}");
    }

    static bool IsJson(string text)
    {
        try
        {
            JsonDocument.Parse(text).Dispose();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
