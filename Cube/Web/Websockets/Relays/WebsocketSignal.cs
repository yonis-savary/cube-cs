namespace Cube.Web.Websockets.Relays;

public sealed record WebsocketSignal(string Channel, string Path, string Payload);
