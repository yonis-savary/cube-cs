using System.Text;
using Cube.Core.Exceptions;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Cube.Tests.Web.Http;

public sealed class StoreProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["name"] = Param.String(),
        ["price_dollar"] = Param.Float(nullable: true).Optional(),
    });
}

public sealed class DeleteProductsRequest : Request
{
    public override RequestSource GetValidatedSource() => RequestSource.Body;

    public override Rule GetRules() => Param.Array(Param.Integer());
}

public sealed class RawScanRequest : Request
{
    public override RequestSource GetValidatedSource() => RequestSource.RawBody;

    public override Rule GetRules() => Param.String(trim: false);
}

public sealed class SubscribeRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["email"] = Param.String(),
        ["newsletter"] = Param.Boolean().Default(false),
        ["referrer_id"] = Param.Integer(nullable: true).Optional(),
    });
}

public sealed class ImportProductsRequest : Request
{
    public override RequestSource GetValidatedSource() => RequestSource.Body;

    public override Rule GetRules() => Param.Array(Param.Integer());

    public override ObjectParam GetQueryRules() => Param.Object(new()
    {
        ["agency_id"] = Param.Integer(),
        ["dry_run"] = Param.Boolean().Default(false),
    });
}

public class RequestTests
{
    static readonly Dictionary<string, string> JsonHeaders = new() { ["Content-Type"] = "application/json" };

    static Request Json(string body, string path = "/products") => new("POST", path, headers: JsonHeaders, body: body);

    [Fact]
    public void PathAndQueryStringAreSplitAndKeptAsSent()
    {
        var request = new Request("get", "/products/?page=2&active=TRUE&deleted=off&note=null&ids[]=1&ids[]=2");

        Assert.Equal("GET", request.Method);
        Assert.Equal("/products", request.Path);
        Assert.Equal("2", request.Query["page"]);
        Assert.Equal("TRUE", request.Query["active"]);
        Assert.Equal("off", request.Query["deleted"]);
        Assert.Equal("null", request.Query["note"]);
        Assert.Equal(new List<object?> { "1", "2" }, request.Query["ids"]);
        Assert.Equal("/", new Request(path: "/").Path);
    }

    [Theory]
    [InlineData("email=ada@shop.test&newsletter=on&referrer_id=12", true, 12L)]
    [InlineData("email=ada@shop.test&referrer_id=null", false, null)]
    [InlineData("email=ada@shop.test&newsletter=false", false, null)]
    public void AFormIsReadByTheRulesOfItsRequest(string form, bool newsletter, long? referrer)
    {
        var request = Request.FromRequest<SubscribeRequest>(new Request("POST", $"/subscribe?{form}"));

        Assert.True(request.IsValid());
        Assert.Equal(newsletter, request.Validated<bool>("newsletter"));
        Assert.Equal(referrer, request.Validated<long?>("referrer_id"));
    }

    [Fact]
    public void AStringRuleKeepsTheWordsAFormSends()
    {
        var request = Request.FromRequest<SubscribeRequest>(new Request("POST", "/subscribe?email=null&newsletter=banana"));

        Assert.Equal("null", request.Query["email"]);
        Assert.False(request.IsValid());
        Assert.Equal("null", Request.FromRequest<SubscribeRequest>(new Request("POST", "/subscribe?email=null")).Validated("email"));
    }

    [Fact]
    public void GivenQueryValuesWinOverTheQueryString()
    {
        var request = new Request(path: "/?page=2", query: new Dictionary<string, object?> { ["page"] = "3" });

        Assert.Equal("3", request.Query["page"]);
    }

    [Fact]
    public void AKeyGivenWithAndWithoutBracketsMergesItsValues()
    {
        var request = new Request(path: "/products?tag=lamp&tag[]=desk");

        Assert.Equal(new List<object?> { "lamp", "desk" }, request.Query["tag"]);
    }

    [Fact]
    public async Task AFormKeyGivenWithAndWithoutBracketsMergesItsValues()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = "multipart/form-data; boundary=cube";
        context.Request.Form = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        {
            ["tag"] = "lamp",
            ["tag[]"] = "desk",
        });

        var request = await Request.FromHttpContext(context);
        await request.LoadBodyAsync();

        Assert.Equal(new List<object?> { "lamp", "desk" }, request.Post["tag"]);
    }

    [Fact]
    public void AJsonObjectBodyFillsThePostBag()
    {
        var request = Json("""{"name":"Lamp","price":12,"ratio":1.5,"tags":["a"],"meta":{"x":null}}""");

        Assert.Equal("Lamp", request.Post["name"]);
        Assert.Equal(12L, request.Post["price"]);
        Assert.Equal(1.5, request.Post["ratio"]);
        Assert.Equal(new List<object?> { "a" }, request.Post["tags"]);
        Assert.Equal(new Dictionary<string, object?> { ["x"] = null }, request.Post["meta"]);
    }

    [Fact]
    public void JsonContentTypesAreRecognized()
    {
        Assert.True(Request.IsJsonContentType("application/json; charset=utf-8"));
        Assert.True(Request.IsJsonContentType("application/problem+json"));
        Assert.False(Request.IsJsonContentType("text/json"));
    }

    [Fact]
    public void AListOrInvalidJsonBodyLeavesThePostBagEmpty()
    {
        Assert.Empty(Json("[1,2]").Post);
        Assert.Empty(Json("{oops").Post);
        Assert.Null(Json("{oops").GetJson());
    }

    [Fact]
    public void ReadersMergeTheBagsTheQueryWinning()
    {
        var request = new Request("POST", "/?name=query", post: new Dictionary<string, object?> { ["name"] = "post", ["price"] = "12" });

        Assert.Equal("query", request.GetParam("name"));
        Assert.Equal("post", request.All(queryGotPriority: false)["name"]);
        Assert.Equal("fallback", request.GetParam("missing", "fallback"));
        Assert.Equal(new Dictionary<string, object?> { ["price"] = "12", ["size"] = "M" },
            request.GetParams(["price", "size"], new Dictionary<string, object?> { ["size"] = "M" }));
    }

    [Fact]
    public void HeadersAreCaseInsensitive()
    {
        var request = new Request(headers: new Dictionary<string, string> { ["X-Api-Key"] = "secret" });

        Assert.Equal("secret", request.GetHeader("x-api-key"));
        Assert.Equal("none", request.GetHeader("missing", "none"));
    }

    [Fact]
    public void ValidatedGivesTheCoercedValues()
    {
        var request = Request.FromRequest<StoreProductRequest>(Json("""{"name":" Lamp ","price_dollar":"12.5","extra":1}"""));

        Assert.True(request.IsValid());
        Assert.Equal("Lamp", request.Validated("name"));
        Assert.Equal(12.5, request.Validated<double>("price_dollar"));
        Assert.Equal(["name", "price_dollar"], ((IReadOnlyDictionary<string, object?>)request.Validated()!).Keys);
        Assert.Equal(new Dictionary<string, object?> { ["name"] = "Lamp" }, request.Only(["name", "extra"]));
        Assert.Equal(new Dictionary<string, object?> { ["extra"] = 1L }, request.Only(["extra"], validated: false));
    }

    [Fact]
    public void ValidatedDistinguishesAnOptionalKeyFromAnUnknownOne()
    {
        var request = Request.FromRequest<StoreProductRequest>(Json("""{"name":"Lamp"}"""));

        Assert.Null(request.Validated("price_dollar"));
        Assert.Contains("[sku]", Assert.Throws<ArgumentException>(() => request.Validated("sku")).Message);
        Assert.Throws<InvalidCastException>(() => request.Validated<long>("name"));
    }

    [Fact]
    public void AssertValidAbortsWithTheErrors()
    {
        var request = Request.FromRequest<StoreProductRequest>(Json("{}"));

        var exception = Assert.Throws<ResponseException>(request.AssertValid);

        Assert.Equal(StatusCode.UnprocessableContent, exception.Response.Status);
        Assert.Equal("""{"name":["name is required"]}""", exception.Response.Body);
    }

    [Fact]
    public void QueryRulesValidateTheQueryBesideTheBody()
    {
        var request = Request.FromRequest<ImportProductsRequest>(Json("[1, 2]", "/products/import?agency_id=12"));

        request.AssertValid();

        Assert.Equal((12L, false), (request.ValidatedQuery<long>("agency_id"), request.ValidatedQuery<bool>("dry_run")));
        Assert.Equal(new List<object?> { 1L, 2L }, request.Validated());
        Assert.Contains("[page]", Assert.Throws<ArgumentException>(() => request.ValidatedQuery("page")).Message);
    }

    [Fact]
    public void AnInvalidQueryAbortsWithItsErrorsBesideTheBodyOnes()
    {
        var request = Request.FromRequest<ImportProductsRequest>(Json("""["a"]""", "/products/import?dry_run=maybe"));

        var exception = Assert.Throws<ResponseException>(request.AssertValid);

        Assert.False(request.IsValid());
        Assert.Equal(StatusCode.UnprocessableContent, exception.Response.Status);
        var errors = System.Text.Json.JsonDocument.Parse(exception.Response.Body).RootElement;
        Assert.Equal(["0", "agency_id", "dry_run"], errors.EnumerateObject().Select(error => error.Name));
    }

    [Fact]
    public void APlainRequestValidatesEveryValue()
    {
        var request = new Request(path: "/?page=1");

        Assert.Equal(new Dictionary<string, object?> { ["page"] = "1" }, request.Validated());
    }

    [Fact]
    public void BodySourceIgnoresTheQueryString()
    {
        var request = Request.FromRequest<DeleteProductsRequest>(Json("[12, 15]", "/products?ids=1"));

        Assert.Equal(new List<object?> { 12L, 15L }, request.Validated());
        Assert.Throws<ArgumentException>(() => request.Validated("ids"));
    }

    [Fact]
    public void RawBodySourceValidatesTheRawString()
    {
        var request = Request.FromRequest<RawScanRequest>(new Request("POST", body: "%PDF-1.7 "));

        Assert.Equal("%PDF-1.7 ", request.Validated());
    }

    [Fact]
    public void FromRequestCopiesEverything()
    {
        var source = new Request("PUT", "/a?x=1", post: new Dictionary<string, object?> { ["y"] = "2" },
            headers: new Dictionary<string, string> { ["X-Test"] = "1" }, body: "raw", ip: "10.0.0.1",
            cookies: new Dictionary<string, string> { ["session"] = "abc" });

        var copy = Request.FromRequest<StoreProductRequest>(source);

        Assert.Equal(("PUT", "/a", "raw", "10.0.0.1"), (copy.Method, copy.Path, copy.Body, copy.Ip));
        Assert.Equal(source.Query, copy.Query);
        Assert.Equal(source.Post, copy.Post);
        Assert.Equal("1", copy.GetHeader("x-test"));
        Assert.Equal("abc", copy.Cookies["session"]);
        Assert.Throws<ArgumentException>(() => Request.FromRequest(typeof(string), source));
    }

    [Fact]
    public async Task FromHttpContextKeepsTheRawPathAndParsesTheBody()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/files/a/b";
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = "/files/a%2Fb?page=2";
        context.Request.ContentType = "application/x-www-form-urlencoded";
        context.Request.Headers.Cookie = "session=abc";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("name=Lamp&active=on"));
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;

        var request = await Request.FromHttpContext(context);
        await request.LoadBodyAsync();

        Assert.Equal("/files/a%2Fb", request.Path);
        Assert.Equal("2", request.Query["page"]);
        Assert.Equal("Lamp", request.Post["name"]);
        Assert.Equal("on", request.Post["active"]);
        Assert.Equal("name=Lamp&active=on", request.Body);
        Assert.Equal("abc", request.Cookies["session"]);
        Assert.Equal("127.0.0.1", request.Ip);
    }

    [Fact]
    public async Task FromHttpContextDecodesAJsonBody()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/products";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"name":"Lamp"}"""));

        var request = await Request.FromHttpContext(context);
        await request.LoadBodyAsync();

        Assert.Equal("/products", request.Path);
        Assert.Equal("Lamp", request.Post["name"]);
    }

    static DefaultHttpContext JsonContext(string path, string json)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = path;
        context.Request.ContentType = "application/json";
        context.Request.ContentLength = Encoding.UTF8.GetByteCount(json);
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return context;
    }

    [Fact]
    public async Task TheBodyIsReadOnlyOnceLoaded()
    {
        var request = await Request.FromHttpContext(JsonContext("/products", """{"name":"Lamp"}"""));

        Assert.False(request.IsBodyLoaded);
        Assert.Throws<InvalidOperationException>(() => request.Body);
        Assert.Throws<InvalidOperationException>(() => request.Post);
    }

    [Fact]
    public async Task ABodyOverTheLimitIsRefused()
    {
        var request = await Request.FromHttpContext(JsonContext("/products", """{"name":"Lamp"}"""));

        var refused = await Assert.ThrowsAsync<ResponseException>(() => request.LoadBodyAsync(maxBodySize: 4));

        Assert.Equal(StatusCode.ContentTooLarge, refused.Response.Status);
    }

    [Fact]
    public async Task TheRouterReadsTheBodyOfAMatchedRouteOnly()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false, maxBodySize: 64));
        router.AddRoutes(Route.Post("/products", (Request request) => Response.Text((string)request.Post["name"]!)));
        var matched = await Request.FromHttpContext(JsonContext("/products", """{"name":"Lamp"}"""));
        var unmatched = await Request.FromHttpContext(JsonContext("/nowhere", """{"name":"Lamp"}"""));
        var tooLarge = await Request.FromHttpContext(JsonContext("/products", $$"""{"name":"{{new string('a', 100)}}"}"""));

        Assert.Equal("Lamp", (await router.Route(matched)).Body);
        Assert.Equal(StatusCode.NotFound, (await router.Route(unmatched)).Status);
        Assert.False(unmatched.IsBodyLoaded);
        Assert.Equal(StatusCode.ContentTooLarge, (await router.Route(tooLarge)).Status);
    }
}
