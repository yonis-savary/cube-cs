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
        Request request;
        try
        {
            request = await Request.FromHttpContext(context);
        }
        catch (Exception exception)
        {
            return Fail(context.Request.Method, context.Request.Path.Value, exception);
        }

        return await Respond(request);
    }

    // What a request gets from the web, without HTTP: the test harness answers through it too
    public static async Task<Response> Respond(Request request, Router? router = null)
    {
        try
        {
            Scope.Current.Provide(request);
            var session = Scope.Current.Provide(Session.FromRequest(request));
            var response = await (router ?? Router.Instance).Route(request);
            return session.SaveInto(response);
        }
        catch (Exception exception)
        {
            return Fail(request.Method, request.Path, exception);
        }
    }

    static async Task HandleWebsocket(HttpContext context)
    {
        var request = Scope.Current.Provide(await Request.FromHttpContext(context));
        Scope.Current.Provide(Session.FromRequest(request));
        await WebsocketRouter.Instance.Handle(context, request);
    }

    static Response Fail(string method, string? path, Exception exception)
    {
        try
        {
            Logger.Instance.LogError(exception, "Unhandled exception on {Method} {Path}", method, path);
            return Response.FromThrowable(exception);
        }
        catch (Exception)
        {
            return new Response(StatusCode.InternalServerError, "Internal Server Error");
        }
    }
}
