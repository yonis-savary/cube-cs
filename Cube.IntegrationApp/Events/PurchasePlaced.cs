using Cube.Events;
using Cube.IntegrationApp.Models;

namespace Cube.IntegrationApp.Events;

public sealed class PurchasePlaced(Purchase purchase) : Event
{
    public Purchase Purchase { get; } = purchase;
}
