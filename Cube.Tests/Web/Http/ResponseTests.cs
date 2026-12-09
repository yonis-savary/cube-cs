using System.Text;
using Cube.Env;
using Cube.Web.Http;
using Microsoft.AspNetCore.Http;

namespace Cube.Tests.Web.Http;

public class ResponseTests
{
    static readonly CorsConfiguration Shop = new(["https://shop.example.org"], "Content-Type", allowCredentials: true, maxAge: 600);

    static Request FromOrigin(string origin) => new(headers: new Dictionary<string, string> { ["Origin"] = origin });

    [Fact]
    public void ConstructorsSetStatusBodyAndType()
    {
        var json = Response.Json(new { id = 1, name = "Lamp" }, StatusCode.Created);

        Assert.Equal((201, """{"id":1,"name":"Lamp"}""", "application/json"), (json.Status, json.Body, json.GetHeader("content-type")));
        Assert.Equal("text/plain; charset=utf-8", Response.Text("hi").GetHeader("Content-Type"));
        Assert.Equal("text/html; charset=utf-8", Response.Html("<p>hi</p>").GetHeader("Content-Type"));
        Assert.Equal((204, ""), (new Response().Status, new Response().Body));
    }

    [Fact]
    public void NamedConstructorsSendAStringAsIsAndAnythingElseAsJson()
    {
        var text = Response.NotFound("No such product");
        var json = Response.Conflict(new[] { 1, 2 });

        Assert.Equal((404, "No such product", null), (text.Status, text.Body, text.GetHeader("Content-Type")));
        Assert.Equal((409, "[1,2]", "application/json"), (json.Status, json.Body, json.GetHeader("Content-Type")));
        Assert.Equal(204, Response.NoContent().Status);
        Assert.Equal(503, Response.ServiceUnavailable().Status);
    }

    [Fact]
    public void RedirectsCarryALocation()
    {
        var response = Response.SeeOther("/products");

        Assert.Equal((303, "/products"), (response.Status, response.GetHeader("location")));
        Assert.Equal(308, Response.PermanentRedirect("/").Status);
    }

    [Fact]
    public void IsOkMeansTwoHundreds()
    {
        Assert.True(Response.Created().IsOk);
        Assert.False(Response.Found("/").IsOk);
    }

    [Fact]
    public void DecorationsAddHeaders()
    {
        var response = Response.Ok("x")
            .WithHeaders(new Dictionary<string, string> { ["X-Frame-Options"] = "SAMEORIGIN" })
            .WithDefaultHeaders(new Dictionary<string, string> { ["x-frame-options"] = "DENY", ["Referrer-Policy"] = "no-referrer" })
            .WithClientCaching(3600);

        Assert.Equal("SAMEORIGIN", response.GetHeader("X-Frame-Options"));
        Assert.Equal("no-referrer", response.GetHeader("Referrer-Policy"));
        Assert.Equal("max-age=3600", response.GetHeader("Cache-Control"));
    }

    [Fact]
    public void CorsHeadersAnswerAnAllowedOrigin()
    {
        var response = Response.Ok().WithCorsHeaders(FromOrigin("https://shop.example.org"), ["GET", "POST"], Shop);

        Assert.Equal("https://shop.example.org", response.GetHeader("Access-Control-Allow-Origin"));
        Assert.Equal("GET, POST", response.GetHeader("Access-Control-Allow-Methods"));
        Assert.Equal("Content-Type", response.GetHeader("Access-Control-Allow-Headers"));
        Assert.Equal("600", response.GetHeader("Access-Control-Max-Age"));
        Assert.Equal("true", response.GetHeader("Access-Control-Allow-Credentials"));
        Assert.Equal("Origin", response.GetHeader("Vary"));
    }

    [Fact]
    public void CorsHeadersIgnoreAnotherOriginButStillVary()
    {
        var response = Response.Ok()
            .WithHeaders(new Dictionary<string, string> { ["Vary"] = "Accept-Encoding" })
            .WithCorsHeaders(FromOrigin("https://evil.example.org"), configuration: Shop);

        Assert.Null(response.GetHeader("Access-Control-Allow-Origin"));
        Assert.Equal("Accept-Encoding, Origin", response.GetHeader("Vary"));
    }

    [Fact]
    public void AnyOriginNeverAllowsCredentials()
    {
        var response = Response.Ok().WithCorsHeaders(FromOrigin("https://any.example.org"), configuration: new CorsConfiguration(["*"], allowCredentials: true));

        Assert.Equal("*", response.GetHeader("Access-Control-Allow-Origin"));
        Assert.Equal("*", response.GetHeader("Access-Control-Allow-Methods"));
        Assert.Null(response.GetHeader("Access-Control-Allow-Credentials"));
        Assert.Null(response.GetHeader("Vary"));
    }

    [Fact]
    public void CorsConfigurationReadsTheEnvironment()
    {
        var environment = new AppEnvironment();
        environment.Set("CORS_ALLOWED_ORIGINS", "https://a.example.org, https://b.example.org");
        environment.Set("CORS_ALLOWED_CREDENTIALS", "true");

        var configuration = AppEnvironment.WithInstance(environment, () => new CorsConfiguration());

        Assert.Equal(["https://a.example.org", "https://b.example.org"], configuration.AllowedOrigins);
        Assert.True(configuration.AllowCredentials);
        Assert.Equal("Content-Type, x-requested-with", configuration.AllowHeaders);
    }

    [Theory]
    [InlineData("dev", true)]
    [InlineData("prod", false)]
    public void FromThrowableOnlyShowsDetailsInDebug(string environmentName, bool showsDetails)
    {
        var environment = new AppEnvironment();
        environment.Set("env", environmentName);

        var response = AppEnvironment.WithInstance(environment, () => Response.FromThrowable(new InvalidOperationException("Stock is negative")));

        Assert.Equal(500, response.Status);
        Assert.Equal(showsDetails, response.Body.Contains("Stock is negative"));
        Assert.StartsWith("Internal Server Error", response.Body);
    }

    [Fact]
    public async Task WriteToSendsStatusHeadersAndBody()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await Response.Json(new { ok = true }).WriteTo(context.Response, TestContext.Current.CancellationToken);

        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("application/json", context.Response.Headers.ContentType);
        Assert.Equal("""{"ok":true}""", Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
    }

    [Theory]
    [InlineData(StatusCode.Continue)]
    [InlineData(StatusCode.NoContent)]
    [InlineData(StatusCode.NotModified)]
    public async Task WriteToSendsNoBodyOnAStatusThatForbidsIt(int status)
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "Lamp");
        try
        {
            foreach (var response in new[] { new Response(status, "Lamp"), Response.File(file, status), Response.Bytes([1, 2], status: status) })
            {
                var context = new DefaultHttpContext();
                context.Response.Body = new MemoryStream();

                await response.WithHeaders(new Dictionary<string, string> { ["ETag"] = "\"v1\"" }).WriteTo(context.Response, TestContext.Current.CancellationToken);

                Assert.Equal((status, "\"v1\""), (context.Response.StatusCode, context.Response.Headers.ETag.ToString()));
                Assert.Equal(0, context.Response.Body.Length);
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void NotModifiedHoldsNoContent() =>
        Assert.Equal((304, ""), (Response.NotModified().Status, Response.NotModified().Body));
}
