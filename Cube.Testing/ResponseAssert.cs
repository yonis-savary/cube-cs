using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cube.Web.Http;
using Xunit;

namespace Cube.Testing;

public sealed class ResponseAssert(Response response)
{
    public Response Response { get; } = response;

    public int Status => Response.Status;

    /// <summary>The body sent, read from the file for a file response, only the requested slice for a <c>206</c>.</summary>
    public string Body => Encoding.UTF8.GetString(Bytes);

    /// <summary>The bytes sent, for a body that is not text.</summary>
    public byte[] Bytes => Response.FilePath is { } path
        ? ReadFile(path, Response.FileRange)
        : Response.Content ?? Encoding.UTF8.GetBytes(Response.Body);

    public JsonElement Json() => JsonDocument.Parse(Body).RootElement.Clone();

    public T? Json<T>() => JsonSerializer.Deserialize<T>(Body, Response.JsonOptions);

    public string? Header(string name) => Response.Headers.GetValueOrDefault(name);

    public ResponseAssert AssertStatus(int expected)
    {
        // The body tells why a route answered another status, the code alone rarely does
        if (Status != expected)
            Assert.Fail($"Expected the status {expected}, got {Status}: {Body}");

        return this;
    }

    public ResponseAssert AssertSuccessful()
    {
        if (!Response.IsOk)
            Assert.Fail($"Expected a successful status, got {Status}: {Body}");

        return this;
    }

    public ResponseAssert AssertOk() => AssertStatus(StatusCode.Ok);

    public ResponseAssert AssertCreated() => AssertStatus(StatusCode.Created);

    public ResponseAssert AssertNoContent() => AssertStatus(StatusCode.NoContent);

    public ResponseAssert AssertBadRequest() => AssertStatus(StatusCode.BadRequest);

    public ResponseAssert AssertUnauthorized() => AssertStatus(StatusCode.Unauthorized);

    public ResponseAssert AssertForbidden() => AssertStatus(StatusCode.Forbidden);

    public ResponseAssert AssertNotFound() => AssertStatus(StatusCode.NotFound);

    public ResponseAssert AssertMethodNotAllowed() => AssertStatus(StatusCode.MethodNotAllowed);

    public ResponseAssert AssertConflict() => AssertStatus(StatusCode.Conflict);

    public ResponseAssert AssertUnprocessableContent() => AssertStatus(StatusCode.UnprocessableContent);

    public ResponseAssert AssertTooManyRequests() => AssertStatus(StatusCode.TooManyRequests);

    public ResponseAssert AssertInternalServerError() => AssertStatus(StatusCode.InternalServerError);

    public ResponseAssert AssertRedirect(string? location = null)
    {
        if (Status / 100 != 3)
            Assert.Fail($"Expected a redirection, got {Status}: {Body}");

        return location is null ? this : AssertHeader("Location", location);
    }

    public ResponseAssert AssertHeader(string name, string expected)
    {
        Assert.Equal(expected, Header(name));
        return this;
    }

    public ResponseAssert AssertHeaderMissing(string name)
    {
        Assert.Null(Header(name));
        return this;
    }

    public ResponseAssert AssertCookie(string name, string? expected = null)
    {
        var cookie = Response.Cookies.LastOrDefault(cookie => cookie.Name == name);
        Assert.True(cookie is not null, $"The response sets no [{name}] cookie");
        if (expected is not null)
            Assert.Equal(expected, cookie.Value);

        return this;
    }

    public ResponseAssert AssertIsJson()
    {
        Assert.True(Request.IsJsonContentType(Header("Content-Type") ?? ""), $"Expected a JSON response, got the type [{Header("Content-Type")}]");
        return this;
    }

    /// <summary>Compares the body to <paramref name="expected"/> serialized as a route would, an anonymous object included.</summary>
    public ResponseAssert AssertJson(object? expected)
    {
        var wanted = JsonSerializer.SerializeToNode(expected, Response.JsonOptions);
        var actual = JsonNode.Parse(Body);
        if (!JsonNode.DeepEquals(wanted, actual))
            Assert.Fail($"Expected the JSON {wanted?.ToJsonString() ?? "null"}, got {Body}");

        return this;
    }

    public ResponseAssert AssertBodyContains(string expected)
    {
        Assert.Contains(expected, Body);
        return this;
    }

    static byte[] ReadFile(string path, ByteRange? range)
    {
        if (range is null)
            return File.ReadAllBytes(path);

        using var file = File.OpenRead(path);
        file.Seek(range.Offset, SeekOrigin.Begin);
        var slice = new byte[range.Length];
        file.ReadExactly(slice);
        return slice;
    }
}
