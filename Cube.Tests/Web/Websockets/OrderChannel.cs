using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.Websockets;

namespace Cube.Tests.Web.Websockets;

public sealed class OrderChannel : Channel
{
    public override string Route => "/test-websockets/orders/{int:order}";

    public override Task<string?> Authorize(IReadOnlyDictionary<string, string> slugs, Request request) =>
        Task.FromResult(request.Query.GetValueOrDefault("token") as string == "staff" ? null : "A staff token is needed");

    public override Rule? GetMessageRule() => Param.Object(new() { ["note"] = Param.String() });

    public override async Task OnMessage(ChannelSubscriber from, object? data)
    {
        var note = (string)((IReadOnlyDictionary<string, object?>)data!)["note"]!;
        if (note == "crash")
            throw new InvalidOperationException("The note service is down");

        await Emit(new { order = from.Slugs["order"], note }, from.Slugs["order"]);
    }
}
