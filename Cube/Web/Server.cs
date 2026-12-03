using System.Diagnostics;
using Cube.Core;
using Cube.Env.Logging;
using Cube.Web.Http;
using Cube.Web.Routing;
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
        application.Run(Handle);
        return application;
    }

    public static Task Run(string[] args) => Build(args).RunAsync();

    public static Task Handle(HttpContext context) => Scope.RunAsync(async () =>
    {
        var stopwatch = Stopwatch.StartNew();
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
            return await Router.Instance.Route(request);
        }
        catch (Exception exception)
        {
            return Fail(context, exception);
        }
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
