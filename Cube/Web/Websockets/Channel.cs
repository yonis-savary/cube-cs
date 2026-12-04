using System.Text;
using System.Text.Json;
using Cube.Helpers;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.Websockets.Relays;

namespace Cube.Web.Websockets;

public abstract class Channel
{
    Routing.Route? pattern;

    public abstract string Route { get; }

    Routing.Route Pattern => pattern ??= new Routing.Route(Route, static () => { });

    public abstract Task<string?> Authorize(IReadOnlyDictionary<string, string> slugs, Request request);

    public virtual Task OnSubscribe(ChannelSubscriber subscriber) => Task.CompletedTask;

    public virtual Task OnUnsubscribe(ChannelSubscriber subscriber) => Task.CompletedTask;

    public virtual async Task<bool> Deliver(ChannelSubscriber subscriber, WebsocketSignal signal)
    {
        await subscriber.SendJson(Encoding.UTF8.GetBytes(signal.Payload));
        return true;
    }

    public virtual Rule? GetMessageRule() => null;

    public virtual Task OnMessage(ChannelSubscriber from, object? data) => Task.CompletedTask;

    public IReadOnlyDictionary<string, string>? Match(string path) => Pattern.MatchPath(path);

    public string GetPath(params object?[] slugValues) => Pattern.BuildPath(slugValues);

    public Task Emit(object? data, params object?[] slugValues) => Emit(data, slugValues, null);

    public Task Emit(object? data, object?[] slugValues, WebsocketRouter? router)
    {
        router ??= WebsocketRouter.Instance;
        return router.Emit(GetType(), GetPath(slugValues), data);
    }

    public async Task Receive(ChannelSubscriber from, string message, int? maxMessagesPerMinute)
    {
        if (GetMessageRule() is not { } rule)
            return;
        if (maxMessagesPerMinute is { } limit && !from.ConsumeMessageAllowance(limit))
        {
            await from.Send(new { error = "Too many messages" });
            return;
        }

        object? data;
        try
        {
            data = JsonHelpers.Parse(message);
        }
        catch (JsonException)
        {
            data = null;
        }

        if (data is not IReadOnlyDictionary<string, object?>)
        {
            await from.Send(new { error = "Message must be a JSON object" });
            return;
        }

        var validation = await rule.ValidateAsync(data);
        if (!validation.IsValid)
        {
            await from.Send(new { error = validation.ToErrors() });
            return;
        }

        await OnMessage(from, validation.Result);
    }
}
