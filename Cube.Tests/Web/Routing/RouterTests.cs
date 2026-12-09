using System.Text.Json;
using Cube.Core;
using Cube.Core.Exceptions;
using Cube.Env.Configuration;
using Cube.Tests.Web.Http;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Web.Routing;

public sealed class Trace
{
    public List<string> Steps { get; } = [];
}

public abstract class TracingMiddleware(Trace trace) : IRouteMiddleware
{
    public async Task<Response> Handle(Request request, Func<Request, Task<Response>> next)
    {
        trace.Steps.Add(GetType().Name);
        return await next(request);
    }
}

public sealed class TraceMiddleware(Trace trace) : TracingMiddleware(trace);

public sealed class CommonMiddleware(Trace trace) : TracingMiddleware(trace);

public sealed class OuterMiddleware(Trace trace) : TracingMiddleware(trace);

public sealed class InnerMiddleware(Trace trace) : TracingMiddleware(trace);

public sealed class ApiKeyMiddleware : IRouteMiddleware
{
    public Task<Response> Handle(Request request, Func<Request, Task<Response>> next) =>
        request.GetHeader("X-Api-Key") == "secret"
            ? next(request)
            : Task.FromResult(Response.Unauthorized("Invalid API key"));
}

public sealed class InvoiceCounter
{
    static int built;

    public int Number { get; } = Interlocked.Increment(ref built);
}

public sealed class InvoiceApi(InvoiceCounter counter) : WebApi
{
    public int Send(Request request) => counter.Number;
}

public sealed class MaintenanceApi : WebApi
{
    public override Task<Response?> Handle(Request request) =>
        Task.FromResult(request.Path == "/maintenance" ? Response.ServiceUnavailable("Down for maintenance") : null);
}

public sealed class GuardedWebhookApi : WebApi
{
    public int Received { get; private set; }

    public override bool UseCommonMiddlewares() => true;

    public override Task<Response?> Handle(Request request)
    {
        if (request.Path != "/webhook")
            return Task.FromResult<Response?>(null);

        Received++;
        return Task.FromResult<Response?>(Response.Text("received"));
    }
}

public sealed class ChoosingApi : WebApi
{
    public override Route? ClaimRoute(Request request) =>
        request.Path.StartsWith("/chosen/") ? Route.Get("/chosen/{int:id}", (Request _, int id) => id * 2) : null;
}

public sealed class TestHealthController : Controller
{
    public override void Routes(Router router) => router.AddRoutes(Route.Get("/test-health", () => "up"));
}

public sealed class SlowRoutesApi : WebApi
{
    public ManualResetEventSlim Started { get; } = new();

    public ManualResetEventSlim Release { get; } = new();

    public override void Routes(Router router)
    {
        Started.Set();
        Release.Wait(TimeSpan.FromSeconds(10));
        router.AddRoutes(Route.Get("/slow", () => "loaded"));
    }
}

public class RouterTests
{
    static Router NewRouter(RouterConfiguration? configuration = null) =>
        new(configuration ?? new RouterConfiguration(loadControllers: false));

    static Task<Response> Send(Router router, string method, string path, IReadOnlyDictionary<string, string>? headers = null, string body = "") =>
        router.Route(new Request(method, path, headers: headers, body: body));

    static Task<T> WithTrace<T>(Trace trace, Func<Task<T>> callback) => Scope.RunAsync(() =>
    {
        Scope.Current.Provide(trace);
        return callback();
    });

    [Fact]
    public async Task AnUnknownPathAnswers404()
    {
        var response = await Send(NewRouter(), "GET", "/nowhere");

        Assert.Equal((404, ""), (response.Status, response.Body));
    }

    [Fact]
    public async Task AWrongMethodAnswers405WithTheAllowedMethods()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/products", () => "list"), Route.Post("/products", () => "store"));

        var response = await Send(router, "DELETE", "/products");

        Assert.Equal(405, response.Status);
        Assert.Equal("Forbidden method, got DELETE method, only GET, HEAD, POST are allowed", response.Body);
        Assert.Equal("GET, HEAD, POST", response.GetHeader("Allow"));
    }

    [Fact]
    public async Task AGetRouteAnswersHeadRequests()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/products", () => "list"), Route.Post("/orders", () => "store"));

        var head = await Send(router, "HEAD", "/products");
        Assert.Equal((200, "\"list\""), (head.Status, head.Body));
        var refused = await Send(router, "HEAD", "/orders");
        Assert.Equal((405, "POST"), (refused.Status, refused.GetHeader("Allow")));
    }

    [Fact]
    public async Task AnOptionsRequestWithoutRouteAnswers204WithCorsAndAllow()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/products", () => "list"));
        var configuration = new Configuration(new CorsConfiguration(["https://shop.example.org"]));

        var response = await Configuration.WithInstanceAsync(configuration, () =>
            Send(router, "OPTIONS", "/products", new Dictionary<string, string> { ["Origin"] = "https://shop.example.org" }));

        Assert.Equal(204, response.Status);
        Assert.Equal("https://shop.example.org", response.GetHeader("Access-Control-Allow-Origin"));
        Assert.Equal("GET, HEAD", response.GetHeader("Access-Control-Allow-Methods"));
        Assert.Equal("GET, HEAD, OPTIONS", response.GetHeader("Allow"));
    }

    [Fact]
    public async Task AnOptionsRequestToAnUnknownPathAnswers404()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/products", () => "list"));

        Assert.Equal(404, (await Send(router, "OPTIONS", "/nowhere")).Status);
    }

    [Fact]
    public async Task EveryResponseCarriesTheSecurityHeaders()
    {
        var router = NewRouter(new RouterConfiguration(loadControllers: false, securityHeaders: new Dictionary<string, string>
        {
            ["X-Frame-Options"] = "DENY",
            ["Referrer-Policy"] = "no-referrer",
        }));
        router.AddRoutes(Route.Get("/framed", () => Response.Ok("x").WithHeaders(new Dictionary<string, string> { ["X-Frame-Options"] = "SAMEORIGIN" })));

        var framed = await Send(router, "GET", "/framed");
        var missing = await Send(router, "GET", "/missing");

        Assert.Equal(("SAMEORIGIN", "no-referrer", "nosniff"), (framed.GetHeader("X-Frame-Options"), framed.GetHeader("Referrer-Policy"), framed.GetHeader("X-Content-Type-Options")));
        Assert.Equal("nosniff", missing.GetHeader("X-Content-Type-Options"));
    }

    [Fact]
    public async Task CallbackResultsAreConvertedToResponses()
    {
        var router = NewRouter();
        router.AddRoutes(
            Route.Get("/void", () => { }),
            Route.Get("/null", () => (object?)null),
            Route.Get("/text", () => "OK"),
            Route.Get("/object", () => new Dictionary<string, object?> { ["id"] = 1 }),
            Route.Get("/response", () => Response.Created("made")),
            Route.Get("/task", async () =>
            {
                await Task.Yield();
                return new[] { 1, 2 };
            }),
            Route.Get("/task-void", () => Task.CompletedTask),
            Route.Get("/value-task", () => ValueTask.FromResult("value")));

        Assert.Equal((204, ""), Answer(await Send(router, "GET", "/void")));
        Assert.Equal((204, ""), Answer(await Send(router, "GET", "/null")));
        Assert.Equal((200, "\"OK\""), Answer(await Send(router, "GET", "/text")));
        Assert.Equal((200, """{"id":1}"""), Answer(await Send(router, "GET", "/object")));
        Assert.Equal((201, "made"), Answer(await Send(router, "GET", "/response")));
        Assert.Equal((200, "[1,2]"), Answer(await Send(router, "GET", "/task")));
        Assert.Equal((204, ""), Answer(await Send(router, "GET", "/task-void")));
        Assert.Equal((200, "\"value\""), Answer(await Send(router, "GET", "/value-task")));

        static (int, string) Answer(Response response) => (response.Status, response.Body);
    }

    [Fact]
    public async Task CallbacksReceiveTheRequestTheSlugsThenInjectedValues()
    {
        var router = NewRouter();
        var trace = new Trace();
        router.AddRoutes(Route.Put("/agency/{agency}/user/{int:user}", (Request request, string agency, int user, Trace injected) =>
        {
            injected.Steps.Add("called");
            return $"{request.Method} {agency} {user + 1} {request.GetSlugObject("user")}";
        }));

        var response = await WithTrace(trace, () => Send(router, "PUT", "/agency/paris/user/12"));

        Assert.Equal("\"PUT paris 13 12\"", response.Body);
        Assert.Equal(["called"], trace.Steps);
    }

    [Fact]
    public async Task ASlugThatDoesNotConvertAnswers404()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/products/{id}", (Request _, int id) => id));

        Assert.Equal(404, (await Send(router, "GET", "/products/abc")).Status);
        Assert.Equal("12", (await Send(router, "GET", "/products/12")).Body);
    }

    [Fact]
    public async Task ARequestSubclassIsValidatedBeforeTheCallback()
    {
        var router = NewRouter();
        var called = false;
        router.AddRoutes(Route.Post("/products", (StoreProductRequest request) =>
        {
            called = true;
            return request.Validated("name");
        }));
        var json = new Dictionary<string, string> { ["Content-Type"] = "application/json" };

        var invalid = await Send(router, "POST", "/products", json, """{"price_dollar":"abc"}""");
        Assert.False(called);
        Assert.Equal(422, invalid.Status);
        Assert.Equal("""{"name":["name is required"],"price_dollar":["price_dollar must be a float, got abc"]}""", invalid.Body);

        var valid = await Send(router, "POST", "/products", json, """{"name":" Lamp "}""");
        Assert.Equal("\"Lamp\"", valid.Body);
    }

    [Fact]
    public async Task AResponseExceptionIsAnsweredAsIs()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Post("/reserve", object () => throw new ResponseException("Not enough stock for product 3", Response.Conflict("Not enough stock"))));

        var response = await Send(router, "POST", "/reserve");

        Assert.Equal((409, "Not enough stock"), (response.Status, response.Body));
    }

    [Fact]
    public async Task OtherExceptionsEscapeTheRouter()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/broken", object () => throw new InvalidOperationException("broken")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Send(router, "GET", "/broken"));
    }

    [Fact]
    public async Task TheFirstDeclaredRouteWins()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/products/{id}", () => "slug"), Route.Get("/products/new", () => "literal"));

        Assert.Equal("\"slug\"", (await Send(router, "GET", "/products/new")).Body);
    }

    [Fact]
    public async Task GroupsJoinPrefixesAndOrderMiddlewares()
    {
        var router = NewRouter(new RouterConfiguration(loadControllers: false, commonMiddlewares: [typeof(CommonMiddleware)]));
        var trace = new Trace();
        router.Group("/api", [typeof(OuterMiddleware)], function: api =>
        {
            api.AddRoutes(Route.Get("/ping", () => "pong"));
            api.Group("/admin", [typeof(InnerMiddleware)], routes: [Route.Get("/users", () => "users", [typeof(TraceMiddleware)])]);
        });

        Assert.Equal(["/api/ping", "/api/admin/users"], router.Routes.Select(route => route.Path));
        var response = await WithTrace(trace, () => Send(router, "GET", "/api/admin/users"));

        Assert.Equal("\"users\"", response.Body);
        Assert.Equal(["TraceMiddleware", "CommonMiddleware", "OuterMiddleware", "InnerMiddleware"], trace.Steps);
    }

    [Fact]
    public async Task GroupsWithASlugPrefixMatch()
    {
        var router = NewRouter();
        router.Group("/agency/{int:agency}", routes: [Route.Get("/users", (Request _, int agency) => agency)]);

        Assert.Equal("5", (await Send(router, "GET", "/agency/5/users")).Body);
        Assert.Equal(404, (await Send(router, "GET", "/agency/x/users")).Status);
    }

    [Fact]
    public void GroupExtrasAreMerged()
    {
        var router = NewRouter();
        router.Group("/reports", extras: new Dictionary<string, object?> { ["scope"] = "billing" }, function: reports =>
            reports.Group(extras: new Dictionary<string, object?> { ["permission"] = "report:read" }, routes: [Route.Get("/", () => "list")]));

        var route = Assert.Single(router.Routes);
        Assert.Equal("/reports", route.Path);
        Assert.Equal(("billing", "report:read"), (route.Extras["scope"], route.Extras["permission"]));
    }

    [Fact]
    public async Task AMiddlewareCanStopTheChain()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Get("/invoices", () => "list", [typeof(ApiKeyMiddleware)]));

        Assert.Equal(401, (await Send(router, "GET", "/invoices")).Status);
        Assert.Equal(200, (await Send(router, "GET", "/invoices", new Dictionary<string, string> { ["X-Api-Key"] = "secret" })).Status);
    }

    [Fact]
    public async Task AMiddlewareRunsBeforeTheRequestIsValidated()
    {
        var router = NewRouter();
        router.AddRoutes(Route.Post("/products", (StoreProductRequest request) => "stored", [typeof(ApiKeyMiddleware)]));

        Assert.Equal(401, (await Send(router, "POST", "/products")).Status);
    }

    [Fact]
    public async Task AnInstanceMethodRunsOnAFreshlyBuiltInstance()
    {
        var router = NewRouter();
        var declaring = new InvoiceApi(new InvoiceCounter());
        router.AddRoutes(Route.Post("/invoices/send", declaring.Send));

        var first = JsonSerializer.Deserialize<int>((await Send(router, "POST", "/invoices/send")).Body);
        var second = JsonSerializer.Deserialize<int>((await Send(router, "POST", "/invoices/send")).Body);

        Assert.NotEqual(declaring.Send(new Request()), first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task ApisAreAskedBeforeTheRoutes()
    {
        var router = NewRouter(new RouterConfiguration(loadControllers: false, apis: [new MaintenanceApi(), new ChoosingApi()], commonMiddlewares: [typeof(CommonMiddleware)]));
        router.AddRoutes(Route.Get("/maintenance", () => "routed"));
        var trace = new Trace();

        var claimed = await WithTrace(trace, () => Send(router, "GET", "/maintenance"));
        var chosen = await WithTrace(trace, () => Send(router, "GET", "/chosen/21"));

        Assert.Equal((503, "Down for maintenance"), (claimed.Status, claimed.Body));
        Assert.Equal("42", chosen.Body);
        Assert.Equal(["CommonMiddleware"], trace.Steps);
    }

    [Fact]
    public async Task AnApiUsingTheCommonMiddlewaresRunsBehindThem()
    {
        var api = new GuardedWebhookApi();
        var router = NewRouter(new RouterConfiguration(loadControllers: false, apis: [api], commonMiddlewares: [typeof(ApiKeyMiddleware)]));
        router.AddRoutes(Route.Get("/health", () => "up"));
        var withKey = new Dictionary<string, string> { ["X-Api-Key"] = "secret" };

        var refused = await Send(router, "POST", "/webhook");
        var received = await Send(router, "POST", "/webhook", withKey);
        var declined = await Send(router, "GET", "/health", withKey);

        Assert.Equal(401, refused.Status);
        Assert.Equal("received", received.Body);
        Assert.Equal(1, api.Received);
        Assert.Equal(200, declined.Status);
    }

    [Fact]
    public async Task ControllersAreDiscovered()
    {
        var router = NewRouter(new RouterConfiguration());

        Assert.Equal("\"up\"", (await Send(router, "GET", "/test-health")).Body);
    }

    [Fact]
    public async Task ARequestArrivingWhileTheRoutesLoadWaitsForThem()
    {
        var api = new SlowRoutesApi();
        var router = NewRouter(new RouterConfiguration(loadControllers: false, apis: [api]));

        var first = Task.Run(() => router.Route(new Request("GET", "/slow")), TestContext.Current.CancellationToken);
        Assert.True(api.Started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var second = Task.Run(() => router.Route(new Request("GET", "/slow")), TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        api.Release.Set();

        Assert.Equal([StatusCode.Ok, StatusCode.Ok], (await Task.WhenAll(first, second)).Select(response => response.Status));
    }

    [Fact]
    public void ReadingTheRoutesLoadsThem()
    {
        var router = NewRouter(new RouterConfiguration(loadControllers: false, apis: [new SlowRoutesApi()]));
        ((SlowRoutesApi)router.Apis[0]).Release.Set();

        Assert.Equal("/slow", Assert.Single(router.Routes).Path);
    }
}
