using Cube.IntegrationApp.Models;
using Cube.IntegrationApp.Schedules;
using Cube.Routines;

namespace Cube.IntegrationApp.Tests;

public sealed class ScheduleTests : IntegrationTestCase
{
    [Fact]
    public async Task TheScheduledTaskCancelsTheStalePurchasesOnly()
    {
        var customer = CreateCustomer();
        var desk = CreateProduct();
        Purchase Place(TimeSpan age, string status = "pending") =>
            new Purchase { CustomerId = customer.Id, ProductId = desk.Id, Quantity = 1, Status = status, CreatedAt = DateTime.UtcNow - age }.Save();
        var stale = Place(TimeSpan.FromDays(2));
        var recent = Place(TimeSpan.FromHours(1));
        var confirmed = Place(TimeSpan.FromDays(2), "confirmed");

        Assert.True(await Scheduler.Instance.Run(Scheduler.Instance.Tasks.Single().Method));

        Assert.Equal(["cancelled", "pending", "confirmed"], new[] { stale, recent, confirmed }.Select(purchase => Purchase.Find(purchase.Id)!.Status));
        Assert.Equal(0, PurchaseTasks.CancelStalePurchases());
    }
}
