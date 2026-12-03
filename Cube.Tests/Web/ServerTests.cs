using System.Text;
using Cube.Core;
using Cube.Env;
using Cube.Env.Sessions;
using Cube.Env.Logging;
using Cube.Tests.Env.Logging;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cube.Tests.Web;

public class ServerTests
{
    static DefaultHttpContext Context(string method, string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        return context;
    }

    static string BodyOf(HttpContext context) => Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());

    static async Task<ListLoggerProvider> Handle(HttpContext context, params Route[] routes)
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(routes);
        var (logger, provider) = ListLoggerProvider.CreateLogger();
        var environment = new AppEnvironment();
        environment.Set("env", "prod");

        await Scope.RunAsync(async () =>
        {
            Scope.Current.Provide(router);
            Scope.Current.Provide(logger);
            Scope.Current.Provide(environment);
            await Server.Handle(context);
        });

        return provider;
    }

    [Fact]
    public async Task HandleRoutesTheRequestAndLogsIt()
    {
        var context = Context("GET", "/ping");

        var provider = await Handle(context, Route.Get("/ping", () => "pong"));

        Assert.Equal((200, "\"pong\""), (context.Response.StatusCode, BodyOf(context)));
        var line = Assert.Single(provider.Lines);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.StartsWith("GET /ping 200 ", line.Message);
    }

    [Fact]
    public async Task TheRequestIsProvidedToItsScope()
    {
        var context = Context("GET", "/whoami");

        await Handle(context, Route.Get("/whoami", () => Scope.Current.Find(typeof(Request)) is Request request ? request.Path : "none"));

        Assert.Equal("\"/whoami\"", BodyOf(context));
    }

    [Fact]
    public async Task AnUncaughtExceptionIsLoggedAndAnswers500()
    {
        var context = Context("GET", "/broken");

        var provider = await Handle(context, Route.Get("/broken", object () => throw new InvalidOperationException("Stock is negative")));

        Assert.Equal((500, "Internal Server Error"), (context.Response.StatusCode, BodyOf(context)));
        var error = provider.Lines.Single(line => line.Level == LogLevel.Error);
        Assert.Equal("Unhandled exception on GET /broken", error.Message);
        Assert.Equal("Stock is negative", error.Exception?.Message);
    }

    [Fact]
    public async Task TheSessionOfARequestIsSavedIntoItsCookie()
    {
        var context = Context("GET", "/cart");
        string? temporaryFile = null;

        await Handle(context, Route.Get("/cart", () =>
        {
            temporaryFile = TemporaryFiles.Instance.Create();
            Session.Instance.Set("cart", "desk");
        }));

        var cookie = context.Response.Headers.SetCookie.ToString();
        Assert.StartsWith("cube_session=", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Contains("httponly", cookie);
        Assert.False(File.Exists(temporaryFile));
    }
}
