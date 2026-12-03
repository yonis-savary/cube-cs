using System.Text.Json;
using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Data.Models;

public sealed class ProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new
    {
        id = product.Id,
        label = product.Name.ToUpperInvariant(),
        available = product.InStock,
    };
}

public sealed class ModelResourceTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Fact]
    public void PresentsOneModelOrMany()
    {
        var resource = new ProductResource();
        var desk = new Product { Id = 1, Name = "Desk", InStock = true };
        var lamp = new Product { Id = 2, Name = "Lamp", InStock = false };

        Assert.Equal("""{"id":1,"label":"DESK","available":true}""", JsonSerializer.Serialize(resource.Of(desk)));
        Assert.Equal(2, resource.Of([desk, lamp]).Count);
        Assert.Equal(typeof(Product), resource.ModelType);
    }

    [Fact]
    public async Task IsInjectedInARouteAndAnsweredAsJson()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        new Product { Name = "Desk" }.Save(database);
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/products/{id}", (Request request, Product product, ProductResource resource) => resource.Of(product)));

        var response = await Database.WithInstanceAsync(database, () => router.Route(new Request("GET", "/products/1")));

        Assert.Equal("""{"id":1,"label":"DESK","available":true}""", response.Body);
    }
}
