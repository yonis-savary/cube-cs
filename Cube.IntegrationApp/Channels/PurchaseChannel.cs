using Cube.IntegrationApp.Models;
using Cube.Security;
using Cube.Web.Http;
using Cube.Web.Websockets;

namespace Cube.IntegrationApp.Channels;

public sealed class PurchaseChannel : Channel
{
    public override string Route => "/purchases/{int:purchase}";

    public override Task<string?> Authorize(IReadOnlyDictionary<string, string> slugs, Request request)
    {
        if (!Authentication.Instance.IsLogged())
            return Task.FromResult<string?>("Login first");

        var purchase = Purchase.Find(long.Parse(slugs["purchase"]));
        var isOwner = purchase?.CustomerId == Authentication.Instance.User<Customer>().Id;
        return Task.FromResult(isOwner ? null : "Not your purchase");
    }
}
