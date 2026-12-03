using Cube.IntegrationApp.Models;

namespace Cube.IntegrationApp.Tests;

public sealed class ProductTests : IntegrationTestCase
{
    [Fact]
    public async Task AnyoneListsAndReadsTheProducts()
    {
        var desk = CreateProduct("Desk");
        CreateProduct("Chair", 45m, 3);

        (await Get("/products")).AssertOk().AssertJson(new[]
        {
            new { id = 2, name = "Chair", price = "45.00", stock = 3 },
            new { id = 1, name = "Desk", price = "120.00", stock = 10 },
        });
        (await Get($"/products/{desk.Id}")).AssertOk().AssertJson(new { id = 1, name = "Desk", price = "120.00", stock = 10 });
        (await Get("/products/42")).AssertNotFound();
    }

    [Fact]
    public async Task ALoggedCustomerManagesTheProducts()
    {
        (await PostJson("/products", new { name = "Lamp", price = 30 })).AssertUnauthorized();
        await LoginAs();

        var created = await PostJson("/products", new { name = "Lamp", price = 30, stock = 5 });
        created.AssertCreated();
        var id = created.Json().GetProperty("id").GetInt64();

        (await PutJson($"/products/{id}", new { name = "Desk lamp", price = 35.5 })).AssertOk();
        AssertModelExists<Product>(new Dictionary<string, object?> { ["name"] = "Desk lamp", ["stock"] = 5 });

        (await Delete($"/products/{id}")).AssertNoContent();
        Assert.Null(Product.Find(id));
    }

    [Fact]
    public async Task AnInvalidProductIsRefused()
    {
        await LoginAs();

        (await PostJson("/products", new { name = "Lamp", price = -1 })).AssertUnprocessableContent();
        (await PostJson("/products", new { price = 10 })).AssertUnprocessableContent();
        Assert.Empty(Product.Select().Fetch());
    }
}
