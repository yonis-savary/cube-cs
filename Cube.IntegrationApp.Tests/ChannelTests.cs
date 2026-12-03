using Cube.Core;
using Cube.Env.Sessions;
using Cube.IntegrationApp.Channels;
using Cube.IntegrationApp.Models;
using Cube.Web.Http;

namespace Cube.IntegrationApp.Tests;

public sealed class ChannelTests : IntegrationTestCase
{
    [Fact]
    public async Task OnlyTheOwnerOfAPurchaseFollowsIt()
    {
        var desk = CreateProduct();
        var grace = CreateCustomer("grace@shop.test", "Grace");
        var hers = new Purchase { CustomerId = grace.Id, ProductId = desk.Id, Quantity = 1, CreatedAt = DateTime.UtcNow }.Save();

        Assert.Equal("Login first", await Authorize(hers));

        var ada = await LoginAs();
        var his = new Purchase { CustomerId = ada.Id, ProductId = desk.Id, Quantity = 1, CreatedAt = DateTime.UtcNow }.Save();

        Assert.Equal("Not your purchase", await Authorize(hers));
        Assert.Null(await Authorize(his));
    }

    // What the websocket router does on a handshake: the session of the browser, then Authorize()
    Task<string?> Authorize(Purchase purchase) => Scope.RunAsync(() =>
    {
        var channel = new PurchaseChannel();
        var path = channel.GetPath(purchase.Id);
        var request = new Request("GET", path, cookies: new Dictionary<string, string>(Cookies));
        Scope.Current.Provide(Session.FromRequest(request));
        return channel.Authorize(channel.Match(path)!, request);
    });
}
