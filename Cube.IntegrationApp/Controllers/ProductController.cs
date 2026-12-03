using Cube.IntegrationApp.Http;
using Cube.IntegrationApp.Models;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.IntegrationApp.Controllers;

public sealed class ProductController : Controller
{
    public override void Routes(Router router)
    {
        router.AddRoutes(
            Route.Get("/products", List),
            Route.Get("/products/{product}", Show));

        router.Group("/", [typeof(MustBeLogged)], function: logged => logged.AddRoutes(
            Route.Post("/products", Store),
            Route.Put("/products/{product}", Update),
            Route.Delete("/products/{product}", Destroy)));
    }

    public static IReadOnlyList<Product> List() => Product.Select().Order("name", "ASC").Fetch();

    public static Product Show(Request request, Product product) => product;

    public static Response Store(StoreProductRequest request) =>
        Response.Created(Product.FromDictionary(request.Only(["name", "price", "stock"])).Save());

    public static Product Update(StoreProductRequest request, Product product) =>
        product.Patch(request.Only(["name", "price", "stock"]));

    public static void Destroy(Request request, Product product) => product.Destroy();
}
