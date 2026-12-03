using Cube.Data.Sql;
using Cube.IntegrationApp.Channels;
using Cube.IntegrationApp.Models;
using Cube.Queues;

namespace Cube.IntegrationApp.Queues;

public sealed record PurchaseToConfirm(long PurchaseId);

public sealed class ConfirmPurchases : JobQueue<PurchaseToConfirm>
{
    public override async Task Handle(PurchaseToConfirm item)
    {
        if (Purchase.Find(item.PurchaseId) is not { Status: "pending" } purchase)
            return;

        // Two purchases of the last items must not both take them
        var confirmed = Database.Instance.Transaction(_ =>
        {
            var product = Product.Find(purchase.ProductId)!;
            purchase.Status = product.Stock >= purchase.Quantity ? "confirmed" : "refused";
            if (purchase.Status == "confirmed")
            {
                product.Stock -= purchase.Quantity;
                product.Save();
            }

            purchase.Save();
            return purchase;
        });

        await new PurchaseChannel().Emit(new { id = confirmed.Id, status = confirmed.Status }, confirmed.Id);
    }
}
