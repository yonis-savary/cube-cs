namespace Cube.Web.Websockets.Relays;

public interface IWebsocketRelay
{
    Task Publish(WebsocketSignal signal);

    Task Subscribe(Func<WebsocketSignal, Task> deliver);
}
