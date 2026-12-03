using System.Diagnostics;
using Cube.Core;
using Cube.Env;
using Cube.Env.Logging;
using Cube.Env.Sessions;
using Cube.Web.Http;
using Cube.Web.Routing;
using Cube.Web.Websockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cube.Web;

public static class Server
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(Logger.Instance.Factory);

        var application = builder.Build();
        application.UseWebSockets();
        application.Run(Handle);
        return application;
    }

    public static Task Run(string[] args) => Build(args).RunAsync();

    public static Task Handle(HttpContext context) => Scope.RunAsync(async () =>
    {
        var stopwatch = Stopwatch.StartNew();
        using var temporaryFiles = Scope.Current.Provide(new TemporaryFiles());
        if (context.WebSockets.IsWebSocketRequest)
        {
            await HandleWebsocket(context);
            return;
        }

        var response = await Respond(context);
        await response.WriteTo(context.Response, context.RequestAborted);

        Logger.Instance.LogInformation("{Method} {Path} {Status} {Elapsed}ms",
            context.Request.Method, context.Request.Path.Value, response.Status, stopwatch.ElapsedMilliseconds);
    });

    static async Task<Response> Respond(HttpContext context)
    {
        try
        {
            var request = Scope.Current.Provide(await Request.FromHttpContext(context));
            var session = Scope.Current.Provide(Session.FromRequest(request));
            var response = await Router.Instance.Route(request);
            return session.SaveInto(response);
        }
        catch (Exception exception)
        {
            return Fail(context, exception);
        }
    }

    static async Task HandleWebsocket(HttpContext context)
    {
        var request = Scope.Current.Provide(await Request.FromHttpContext(context));
        Scope.Current.Provide(Session.FromRequest(request));
        await WebsocketRouter.Instance.Handle(context, request);
    }

    static Response Fail(HttpContext context, Exception exception)
    {
        try
        {
            Logger.Instance.LogError(exception, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path.Value);
            return Response.FromThrowable(exception);
        }
        catch (Exception)
        {
            return new Response(StatusCode.InternalServerError, "Internal Server Error");
        }
    }
}
