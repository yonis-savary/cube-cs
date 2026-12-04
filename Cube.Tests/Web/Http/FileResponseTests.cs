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
}
