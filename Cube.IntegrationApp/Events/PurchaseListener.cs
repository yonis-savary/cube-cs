using Cube.Events;
using Cube.IntegrationApp.Queues;

namespace Cube.IntegrationApp.Events;

public sealed class PurchaseListener(ConfirmPurchases queue) : EventListener
{
    public override void Register(EventDispatcher events) =>
        events.On<PurchasePlaced>(placed => queue.Push(new PurchaseToConfirm(placed.Purchase.Id)));
}
