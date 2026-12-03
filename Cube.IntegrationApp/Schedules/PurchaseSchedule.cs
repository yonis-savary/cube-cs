using Cube.IntegrationApp.Models;
using Cube.Routines;

namespace Cube.IntegrationApp.Schedules;

public sealed class PurchaseSchedule : Schedule
{
    public override void Tasks(Scheduler scheduler) => scheduler.Add("0 * * * *", PurchaseTasks.CancelStalePurchases);
}

public static class PurchaseTasks
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromDays(1);

    public static int CancelStalePurchases()
    {
        var stale = Purchase.Select()
            .Where("status", "pending")
            .Where("created_at", DateTime.UtcNow - StaleAfter, "<")
            .Fetch();

        foreach (var purchase in stale)
        {
            purchase.Status = "cancelled";
            purchase.Save();
        }

        return stale.Count;
    }
}
