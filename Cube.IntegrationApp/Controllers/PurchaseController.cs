using Cube.IntegrationApp.Events;
using Cube.IntegrationApp.Http;
using Cube.IntegrationApp.Models;
using Cube.Security;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.IntegrationApp.Controllers;

public sealed class PurchaseController : Controller
{
    public override void Routes(Router router) =>
        router.Group("/purchases", [typeof(MustBeLogged)], function: logged => logged.AddRoutes(
            Route.Get("/", List),
            Route.Post("/", Place)));

    public static Task<IReadOnlyList<Purchase>> List() =>
        Purchase.Select().Where("customer_id", Authentication.Instance.User<Customer>().Id).Order("id", "ASC").FetchAsync();

    public static async Task<Response> Place(PlacePurchaseRequest request)
    {
        var product = request.Validated<Product>("product")!;
        var quantity = request.Validated<long>("quantity");
        if (product.Stock < quantity)
            return Response.Conflict($"Only {product.Stock} {product.Name} left");

        var purchase = await new Purchase
        {
            CustomerId = Authentication.Instance.User<Customer>().Id,
            ProductId = product.Id,
            Quantity = quantity,
            CreatedAt = DateTime.UtcNow,
        }.SaveAsync();

        new PurchasePlaced(purchase).Dispatch();
        return Response.Created(purchase);
    }
}
