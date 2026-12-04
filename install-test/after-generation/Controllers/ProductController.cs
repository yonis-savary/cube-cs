using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;
using Shop.Models;

namespace Shop.Controllers;

public sealed class ProductController : Controller
{
    public override void Routes(Router router) => router.AddRoutes(
        Route.Get("/products", List),
        Route.Post("/products", Store));

    public static Task<IReadOnlyList<Product>> List() => Product.Select().FetchAsync();

    public static async Task<Response> Store(Request request) =>
        Response.Created(await new Product { Name = (string)request.GetParam("name")!, CreatedAt = DateTime.UtcNow }.SaveAsync());
}
