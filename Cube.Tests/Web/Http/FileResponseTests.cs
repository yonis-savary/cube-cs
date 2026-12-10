using System.Text;
using Cube.Web.Http;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;

namespace Cube.Tests.Web.Http;

public sealed class FileResponseTests : IDisposable
{
    readonly string directory = Directory.CreateTempSubdirectory("cube-files-").FullName;

    public void Dispose() => Directory.Delete(directory, true);

    string Write(string name, string content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    static async Task<string> Sent(Response response)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await response.WriteTo(context.Response, TestContext.Current.CancellationToken);
        return Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
    }

    [Fact]
    public async Task AFileIsSentWithItsType()
    {
        var response = Response.File(Write("catalog.css", "body { margin: 0 }"));

        Assert.Equal("text/css", response.GetHeader("Content-Type"));
        Assert.Equal("body { margin: 0 }", await Sent(response));
    }

    [Fact]
    public void ADownloadIsAnAttachment()
    {
        var response = Response.Download(Write("invoice.pdf", "%PDF-1.7"), attachmentFile: "facture n°1 \"mai\".pdf");

        Assert.Equal("application/octet-stream", response.GetHeader("Content-Type"));
        Assert.Equal("attachment; filename=\"facture n_1 _mai_.pdf\"; filename*=UTF-8''facture%20n%C2%B01%20%22mai%22.pdf", response.GetHeader("Content-Disposition"));
        Assert.Equal("attachment; filename=\"invoice.pdf\"; filename*=UTF-8''invoice.pdf", Response.Download(Path.Combine(directory, "invoice.pdf")).GetHeader("Content-Disposition"));
    }

    [Fact]
    public async Task BytesAreSentAsIs()
    {
        byte[] archive = [0x50, 0x4B, 0x03, 0x04, 0xFF, 0x00, 0xC3];
        var response = Response.Bytes(archive, attachmentFile: "backup.zip");

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await response.WriteTo(context.Response, TestContext.Current.CancellationToken);

        Assert.Equal(archive, ((MemoryStream)context.Response.Body).ToArray());
        Assert.Equal("application/octet-stream", response.GetHeader("Content-Type"));
        Assert.Equal("attachment; filename=\"backup.zip\"; filename*=UTF-8''backup.zip", response.GetHeader("Content-Disposition"));
        Assert.Equal("image/png", Response.Bytes([0x89], "image/png").GetHeader("Content-Type"));
        Assert.Null(Response.Bytes([0x89]).GetHeader("Content-Disposition"));
    }

    [Fact]
    public async Task ARouteServesAFile()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(
            Route.File("/robots.txt", Write("robots.txt", "User-agent: *")),
            Route.File("/missing.txt", Path.Combine(directory, "missing.txt")));

        var served = await router.Route(new Request("GET", "/robots.txt"));
        var missing = await router.Route(new Request("GET", "/missing.txt"));

        Assert.Equal(("User-agent: *", "text/plain"), (await Sent(served), served.GetHeader("Content-Type")));
        Assert.Equal(StatusCode.NotFound, missing.Status);
    }

    [Fact]
    public async Task ACookieIsWrittenToTheResponse()
    {
        var context = new DefaultHttpContext();

        await Response.Ok().WithCookie("theme", "dark", new CookieOptions { HttpOnly = true }).WriteTo(context.Response, TestContext.Current.CancellationToken);

        Assert.Equal("theme=dark; path=/; httponly", context.Response.Headers.SetCookie.ToString());
    }

    async Task<(Response Response, string Sent)> Ranged(string method, IReadOnlyDictionary<string, string> headers)
    {
        const string content = "0123456789";
        var track = Path.Combine(directory, "track.mp3");
        if (!File.Exists(track))
            Write("track.mp3", content);

        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.File("/track.mp3", track));
        var response = await router.Route(new Request(method, "/track.mp3", headers: headers));

        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Response.Body = new MemoryStream();
        await response.WriteTo(context.Response, TestContext.Current.CancellationToken);
        Assert.Equal(context.Response.ContentLength, response.Status == StatusCode.RangeNotSatisfiable ? null : response.FileRange?.Length ?? content.Length);
        return (response, Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
    }

    [Theory]
    [InlineData("bytes=2-5", 2L, 4L)]
    [InlineData("bytes=7-", 7L, 3L)]
    [InlineData("bytes=-3", 7L, 3L)]
    [InlineData("bytes=-30", 0L, 10L)]
    [InlineData("bytes=4-99999999999999999999999", 4L, 6L)]
    [InlineData("Bytes = 0-0", 0L, 1L)]
    public void ARangeSelectsASlice(string header, long offset, long length) =>
        Assert.Equal(new ByteRange(offset, length), ByteRange.Parse(header, 10));

    [Theory]
    [InlineData("bytes=10-")]
    [InlineData("bytes=10-12")]
    [InlineData("bytes=-0")]
    public void ARangeOutsideTheFileIsUnsatisfiable(string header) =>
        Assert.False(ByteRange.Parse(header, 10)!.IsSatisfiable);

    [Theory]
    [InlineData("bytes=5-2")]
    [InlineData("bytes=0-1,4-5")]
    [InlineData("bytes=a-b")]
    [InlineData("bytes=+1-2")]
    [InlineData("bytes=-")]
    [InlineData("items=0-1")]
    [InlineData("0-1")]
    public void AMalformedOrMultipleRangeIsIgnored(string header) =>
        Assert.Null(ByteRange.Parse(header, 10));

    [Fact]
    public void AnEmptyFileHasNoSatisfiableRange()
    {
        Assert.False(ByteRange.Parse("bytes=0-", 0)!.IsSatisfiable);
        Assert.False(ByteRange.Parse("bytes=-5", 0)!.IsSatisfiable);
    }

    [Fact]
    public async Task AFileAdvertisesRangesAndItsValidators()
    {
        var (response, sent) = await Ranged("GET", new Dictionary<string, string>());

        Assert.Equal((StatusCode.Ok, "0123456789"), (response.Status, sent));
        Assert.Equal("bytes", response.GetHeader("Accept-Ranges"));
        Assert.NotNull(response.GetHeader("ETag"));
        Assert.EndsWith(" GMT", response.GetHeader("Last-Modified"));
    }

    [Fact]
    public async Task ARangeIsAnsweredWithThatSliceOnly()
    {
        var (response, sent) = await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=3-6" });

        Assert.Equal((StatusCode.PartialContent, "3456"), (response.Status, sent));
        Assert.Equal("bytes 3-6/10", response.GetHeader("Content-Range"));
        Assert.Equal("audio/mpeg", response.GetHeader("Content-Type"));
    }

    [Fact]
    public async Task AnUnsatisfiableRangeAnswers416WithTheSize()
    {
        var (response, sent) = await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=50-" });

        Assert.Equal((StatusCode.RangeNotSatisfiable, ""), (response.Status, sent));
        Assert.Equal("bytes */10", response.GetHeader("Content-Range"));
        Assert.Null(response.GetHeader("Content-Type"));
    }

    [Theory]
    [InlineData("bytes=0-1,4-5")]
    [InlineData("bytes=9-2")]
    public async Task AnIgnoredRangeSendsTheWholeFile(string header)
    {
        var (response, sent) = await Ranged("GET", new Dictionary<string, string> { ["Range"] = header });

        Assert.Equal((StatusCode.Ok, "0123456789"), (response.Status, sent));
        Assert.Null(response.GetHeader("Content-Range"));
    }

    [Fact]
    public async Task AHeadIgnoresTheRangeAndSendsNoBody()
    {
        var (response, sent) = await Ranged("HEAD", new Dictionary<string, string> { ["Range"] = "bytes=3-6" });

        Assert.Equal((StatusCode.Ok, ""), (response.Status, sent));
    }

    [Fact]
    public async Task IfRangeKeepsTheRangeOnlyForTheCurrentFile()
    {
        var etag = (await Ranged("GET", new Dictionary<string, string>())).Response.GetHeader("ETag")!;
        var modified = (await Ranged("GET", new Dictionary<string, string>())).Response.GetHeader("Last-Modified")!;

        Assert.Equal(StatusCode.PartialContent, (await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=0-1", ["If-Range"] = etag })).Response.Status);
        Assert.Equal(StatusCode.PartialContent, (await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=0-1", ["If-Range"] = modified })).Response.Status);
        Assert.Equal(StatusCode.Ok, (await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=0-1", ["If-Range"] = "\"stale\"" })).Response.Status);
        Assert.Equal(StatusCode.Ok, (await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=0-1", ["If-Range"] = "W/" + etag })).Response.Status);
        Assert.Equal(StatusCode.Ok, (await Ranged("GET", new Dictionary<string, string> { ["Range"] = "bytes=0-1", ["If-Range"] = "Thu, 01 Jan 2004 00:00:00 GMT" })).Response.Status);
    }

    [Fact]
    public async Task ARangeOnAnotherStatusIsIgnored()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/offline", () => Response.File(Write("offline.html", "<p>offline</p>"), StatusCode.ServiceUnavailable)));

        var response = await router.Route(new Request("GET", "/offline", headers: new Dictionary<string, string> { ["Range"] = "bytes=0-1" }));

        Assert.Equal((StatusCode.ServiceUnavailable, null), (response.Status, response.FileRange));
    }
}
