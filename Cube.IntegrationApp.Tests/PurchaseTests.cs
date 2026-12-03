using Cube.Core;
using Cube.IntegrationApp.Models;
using Cube.IntegrationApp.Queues;

namespace Cube.IntegrationApp.Tests;

public sealed class PurchaseTests : IntegrationTestCase
{
    static ConfirmPurchases Queue => Injector.Instance.Instanciate<ConfirmPurchases>();

    [Fact]
    public async Task APlacedPurchaseIsConfirmedByTheQueue()
    {
        var desk = CreateProduct(stock: 3);
        await LoginAs();

        var placed = await PostJson("/purchases", new { product = desk.Id, quantity = 2 });

        placed.AssertCreated().AssertJson(new { id = 1, customer_id = 1, product_id = 1, quantity = 2, status = "pending", created_at = placed.Json().GetProperty("created_at").GetString() });
        Assert.True(await Queue.ProcessNext());
        Assert.False(await Queue.ProcessNext());
        Assert.Equal("confirmed", Purchase.Find(1)!.Status);
        Assert.Equal(1, Product.Find(desk.Id)!.Stock);
    }

    [Fact]
    public async Task TheQueueRefusesAPurchaseTheStockCannotServeAnymore()
    {
        var desk = CreateProduct(stock: 2);
        await LoginAs();

        (await PostJson("/purchases", new { product = desk.Id, quantity = 2 })).AssertCreated();
        (await PostJson("/purchases", new { product = desk.Id, quantity = 2 })).AssertCreated();
        while (await Queue.ProcessNext())
        {
        }

        Assert.Equal(["confirmed", "refused"], Purchase.Select().Order("id", "ASC").Fetch().Select(purchase => purchase.Status));
        Assert.Equal(0, Product.Find(desk.Id)!.Stock);
    }

    [Fact]
    public async Task APurchaseOverTheStockIsRefusedAtOnce()
    {
        var desk = CreateProduct(stock: 1);
        await LoginAs();

        (await PostJson("/purchases", new { product = desk.Id, quantity = 2 })).AssertConflict().AssertBodyContains("Only 1 Desk left");
        (await PostJson("/purchases", new { product = 42, quantity = 1 })).AssertUnprocessableContent();
        Assert.False(await Queue.ProcessNext());
    }

    [Fact]
    public async Task ACustomerListsTheirOwnPurchasesOnly()
    {
        var desk = CreateProduct();
        var other = CreateCustomer("grace@shop.test", "Grace");
        new Purchase { CustomerId = other.Id, ProductId = desk.Id, Quantity = 1, CreatedAt = DateTime.UtcNow }.Save();
        await LoginAs();

        (await PostJson("/purchases", new { product = desk.Id, quantity = 1 })).AssertCreated();

        var listed = (await Get("/purchases")).AssertOk().Json();
        Assert.Equal(2, Assert.Single(listed.EnumerateArray()).GetProperty("id").GetInt64());
    }
}
