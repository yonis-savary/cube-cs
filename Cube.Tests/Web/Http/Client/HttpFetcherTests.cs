using System.Net;
using System.Text;
using Cube.Core;
using Cube.Web.Http;
using Cube.Web.Http.Client;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace Cube.Tests.Web.Http.Client;

public sealed class HttpFetcherTests : IAsyncLifetime
{
    WebApplication? application;
    string address = "";

    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        application = builder.Build();

        application.MapGet("/agent", (HttpContext context) => context.Request.Headers.UserAgent.ToString());
        application.MapMethods("/method", ["GET", "POST"], (HttpContext context) => $"{context.Request.Method} {context.Request.Headers.Authorization}");
        application.MapGet("/redirect/{count:int}", (int count) => HttpResults.Redirect(count == 0 ? "/agent" : $"/redirect/{count - 1}"));
        application.MapPost("/post", () => HttpResults.Redirect("/method"));
        application.MapGet("/elsewhere", () => HttpResults.Redirect("ftp://files.test/agent"));
        application.MapGet("/to-refused", () => HttpResults.Redirect("/refused/page"));
        application.MapGet("/to-other-origin", (HttpContext context) => HttpResults.Redirect($"http://localhost:{context.Connection.LocalPort}/method"));
        application.MapGet("/slow", async () =>
        {
            await Task.Delay(3000);
            return "late";
        });
        application.MapGet("/declared-large", () => HttpResults.Text(new string('x', 1001)));
        application.MapGet("/streamed-large", async (HttpContext context) =>
        {
            for (var chunk = 0; chunk < 11; chunk++)
                await context.Response.Body.WriteAsync(new byte[100]);
        });
        application.MapGet("/gzip", (HttpContext context) =>
        {
            context.Response.Headers.ContentEncoding = "gzip";
            return HttpResults.Bytes([0x1f, 0x8b, 1, 2, 3], "application/octet-stream");
        });

        await application.StartAsync(Cancellation);
        address = application.Urls.First();
    }

    public async ValueTask DisposeAsync()
    {
        await application!.StopAsync(Cancellation);
        await application.DisposeAsync();
    }

    [Fact]
    public async Task AResponseCarriesItsStatusHeadersAndBodyBytes()
    {
        using var fetcher = new BoundedFetcher();

        var result = await fetcher.Get($"{address}/agent", cancellation: Cancellation);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.Response.Status);
        Assert.StartsWith("text/plain", result.Response.GetHeader("content-type"));
        Assert.Equal("Mozilla/5.0 (compatible; cube-cs tests)", result.Response.Text);
    }

    [Theory]
    [InlineData("X-Tenant", "shop\r\nX-Injected: 1")]
    [InlineData("X-Tenant", "shop\nX-Injected: 1")]
    [InlineData("X-Tenant", "shop\0")]
    [InlineData("X-Tenant\r\nX-Injected", "1")]
    public async Task AHeaderHoldingALineBreakIsRefused(string name, string value)
    {
        using var fetcher = new BoundedFetcher();

        var result = await fetcher.Send(new HttpFetchRequest("GET", new Uri($"{address}/agent"), new Dictionary<string, string> { [name] = value }), Cancellation);

        Assert.Equal(HttpFetchFailure.InvalidHeader, result.Failure);
    }

    [Fact]
    public async Task RedirectionsAreFollowedUpToTheLimit()
    {
        using var fetcher = new BoundedFetcher();

        var followed = await fetcher.Get($"{address}/redirect/1", cancellation: Cancellation);
        var stopped = await fetcher.Get($"{address}/redirect/2", cancellation: Cancellation);

        Assert.Equal(new Uri($"{address}/agent"), followed.Response!.Url);
        Assert.Equal(302, stopped.Response!.Status);
        Assert.Equal("/agent", stopped.Response.GetHeader("Location"));
    }

    [Fact]
    public async Task ARedirectionLeavingHttpIsNotFollowed()
    {
        using var fetcher = new HttpFetcher();

        var result = await fetcher.Get($"{address}/elsewhere", cancellation: Cancellation);

        Assert.Equal(302, result.Response!.Status);
    }

    [Fact]
    public async Task HandleRedirectionDecidesWhichRedirectionIsFollowed()
    {
        using var fetcher = new SameHostFetcher();

        Assert.Equal(302, (await fetcher.Get($"{address}/to-refused", cancellation: Cancellation)).Response!.Status);
        Assert.Equal(302, (await fetcher.Get($"{address}/to-other-origin", cancellation: Cancellation)).Response!.Status);
        Assert.Equal(200, (await fetcher.Get($"{address}/redirect/1", cancellation: Cancellation)).Response!.Status);
    }

    [Fact]
    public async Task AnExceptionFromHandleRedirectionReachesTheCaller()
    {
        using var fetcher = new ThrowingRedirectionFetcher();

        await Assert.ThrowsAsync<InvalidOperationException>(() => fetcher.Get($"{address}/redirect/0", cancellation: Cancellation));
    }

    [Fact]
    public async Task APostRedirectedGoesOnWithAGetAndCredentialsStayWithTheirOrigin()
    {
        using var fetcher = new HttpFetcher();
        var authorization = new Dictionary<string, string> { ["Authorization"] = "Bearer secret" };

        var post = await fetcher.Send(new HttpFetchRequest("POST", new Uri($"{address}/post"), authorization, [1]), Cancellation);
        var otherOrigin = await fetcher.Get($"{address}/to-other-origin", authorization, Cancellation);

        Assert.Equal("GET Bearer secret", post.Response!.Text);
        Assert.Equal("GET ", otherOrigin.Response!.Text);
    }

    [Fact]
    public async Task CredentialHeadersOfASubclassStayWithTheirOrigin()
    {
        using var scope = Scope.Begin();
        Scope.Current.Provide(new HttpMocks()).Mock<ApiKeyFetcher>(
            Route.Get("/same", () => Response.Found("https://api.test/key")),
            Route.Get("/other", () => Response.Found("https://other.test/key")),
            Route.Get("/key", (Request request) => Response.Text($"{request.GetHeader("X-Api-Key")}|{request.GetHeader("Authorization")}")));
        using var fetcher = new ApiKeyFetcher();
        var headers = new Dictionary<string, string> { ["X-Api-Key"] = "secret", ["Authorization"] = "Bearer secret" };

        Assert.Equal("secret|Bearer secret", (await fetcher.Get("https://api.test/same", headers, Cancellation)).Response!.Text);
        Assert.Equal("|Bearer secret", (await fetcher.Get("https://api.test/other", headers, Cancellation)).Response!.Text);
    }

    [Fact]
    public async Task ARedirectionFromHttpsDownToHttpIsNotFollowedUnlessAllowed()
    {
        using var scope = Scope.Begin();
        var mocks = Scope.Current.Provide(new HttpMocks());
        Route[] routes = [Route.Get("/down", () => Response.Found("http://shop.test/")), Route.Get("/", () => Response.Text("plain"))];
        mocks.Mock<FaviconFetcher>(routes).Mock<DowngradingFetcher>(routes);
        using var fetcher = new FaviconFetcher();
        using var downgrading = new DowngradingFetcher();

        Assert.Equal(302, (await fetcher.Get("https://shop.test/down", cancellation: Cancellation)).Response!.Status);
        Assert.Equal("plain", (await downgrading.Get("https://shop.test/down", cancellation: Cancellation)).Response!.Text);
    }

    [Theory]
    [InlineData("/slow", HttpFetchFailure.Timeout)]
    [InlineData("/declared-large", HttpFetchFailure.TooLarge)]
    [InlineData("/streamed-large", HttpFetchFailure.TooLarge)]
    public async Task ATimeoutOrABodyOverTheCapIsAFailure(string path, HttpFetchFailure failure)
    {
        using var fetcher = new BoundedFetcher();

        var result = await fetcher.Get($"{address}{path}", cancellation: Cancellation);

        Assert.False(result.IsSuccess);
        Assert.Equal(failure, result.Failure);
        Assert.Contains(path, result.Message);
    }

    [Fact]
    public async Task ACompressedBodyIsNotDecompressed()
    {
        using var fetcher = new HttpFetcher();

        var result = await fetcher.Get($"{address}/gzip", cancellation: Cancellation);

        Assert.Equal([0x1f, 0x8b, 1, 2, 3], result.Response!.Body);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("[::1]")]
    [InlineData("localhost")]
    public async Task APublicOnlyFetcherRefusesTheLocalNetwork(string host)
    {
        using var fetcher = new PublicFetcher();
        var port = new Uri(address).Port;

        var result = await fetcher.Get($"http://{host}:{port}/agent", cancellation: Cancellation);

        Assert.Equal(HttpFetchFailure.NonPublicAddress, result.Failure);
        Assert.Equal($"Refused to reach [{host.Trim('[', ']')}]: it resolves to an address that is not public", result.Message);
    }

    [Fact]
    public async Task AnUnreachableHostOrAnInvalidUrlIsAFailure()
    {
        using var fetcher = new HttpFetcher();

        Assert.Equal(HttpFetchFailure.Unreachable, (await fetcher.Get("http://nowhere.invalid/", cancellation: Cancellation)).Failure);
        Assert.Equal(HttpFetchFailure.InvalidUrl, (await fetcher.Get("/relative", cancellation: Cancellation)).Failure);
        Assert.Equal(HttpFetchFailure.InvalidUrl, (await fetcher.Get("ftp://files.test/", cancellation: Cancellation)).Failure);
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.20.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("::ffff:8.8.8.8", true)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("64:ff9b::808:808", true)]
    [InlineData("::127.0.0.1", false)]
    [InlineData("::8.8.8.8", false)]
    [InlineData("::ffff:0:7f00:1", false)]
    [InlineData("::ffff:0:808:808", false)]
    [InlineData("fec0::1", false)]
    [InlineData("64:ff9b:1::a00:1", false)]
    [InlineData("64:ff9b:1::808:808", false)]
    public void AnAddressIsPublicOnlyWhenGloballyReachable(string address, bool isPublic) =>
        Assert.Equal(isPublic, IpAddresses.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("https://shop.test/products/list", "/favicon.ico", "https://shop.test/favicon.ico")]
    [InlineData("https://shop.test/products/list", "icon.png", "https://shop.test/products/icon.png")]
    [InlineData("https://shop.test/", "//cdn.test/icon.png", "https://cdn.test/icon.png")]
    [InlineData("https://shop.test/", " http://other.test/a.ico ", "http://other.test/a.ico")]
    [InlineData("https://shop.test/", "data:image/png;base64,AAAA", null)]
    [InlineData("https://shop.test/", "javascript:alert(1)", null)]
    public void AReferenceResolvesAgainstItsBaseUrl(string baseUrl, string reference, string? expected) =>
        Assert.Equal(expected, HttpFetcher.ResolveUrl(new Uri(baseUrl), reference)?.ToString());

    [Fact]
    public async Task AMockedFetcherIsAnsweredByItsRoutesWithoutTheNetwork()
    {
        using var scope = Scope.Begin();
        Scope.Current.Provide(new HttpMocks()).Mock<FaviconFetcher>(
            Route.Get("/", () => Response.Html("<i>")),
            Route.Get("/old", () => Response.Found("https://unreachable.test/")),
            Route.Get("/large", () => Response.Text(new string('x', 21))),
            Route.Get("/{name}", (Request request) => Response.Text($"{request.SlugValues["name"]} on {request.GetHeader("Host")}")));
        using var fetcher = new FaviconFetcher();

        Assert.Equal("<i>", (await fetcher.Get("https://unreachable.test/", cancellation: Cancellation)).Response!.Text);
        Assert.Equal("<i>", (await fetcher.Get("https://unreachable.test/old", cancellation: Cancellation)).Response!.Text);
        Assert.Equal("a on b.test", (await fetcher.Get("https://b.test/a", cancellation: Cancellation)).Response!.Text);
        Assert.Equal(HttpFetchFailure.TooLarge, (await fetcher.Get("https://unreachable.test/large", cancellation: Cancellation)).Failure);
        Assert.Equal(404, (await fetcher.Get("https://unreachable.test/a/b", cancellation: Cancellation)).Response!.Status);
        Assert.Equal(HttpFetchFailure.Unreachable, (await new HttpFetcher().Get("http://nowhere.invalid/", cancellation: Cancellation)).Failure);
    }

    [Fact]
    public async Task AFetcherWithASocketPathReachesTheServerListeningOnIt()
    {
        var socketPath = Path.Combine(Path.GetTempPath(), $"cube-fetcher-{Guid.NewGuid():N}.sock");
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.ListenUnixSocket(socketPath));
        await using var sandbox = builder.Build();
        sandbox.MapPost("/runs", async (HttpContext context) => $"{context.Request.Host} {await new StreamReader(context.Request.Body).ReadToEndAsync()}");
        await sandbox.StartAsync(Cancellation);

        try
        {
            using var fetcher = new UnixSocketFetcher(socketPath);
            var result = await fetcher.Send(new HttpFetchRequest("POST", new Uri("http://sandbox/runs"), body: Encoding.UTF8.GetBytes("ping")), Cancellation);

            Assert.Equal("sandbox ping", result.Response!.Text);
            Assert.Equal(HttpFetchFailure.Unreachable, (await new UnixSocketFetcher(socketPath + ".missing").Get("http://sandbox/runs", cancellation: Cancellation)).Failure);
        }
        finally
        {
            await sandbox.StopAsync(Cancellation);
            File.Delete(socketPath);
        }
    }
}
