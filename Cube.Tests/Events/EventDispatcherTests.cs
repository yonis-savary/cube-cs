using Cube.Events;

namespace Cube.Tests.Events;

public sealed class OrderShipped(string reference) : Event
{
    public string Reference { get; } = reference;
}

public sealed class DiscoveredOrderShipped : Event;

public sealed class ShippingListener : EventListener
{
    public static int Calls;

    public override void Register(EventDispatcher events) =>
        events.On<DiscoveredOrderShipped>(_ => Interlocked.Increment(ref Calls));
}

public sealed class EventDispatcherTests
{
    [Fact]
    public void CallsTheListenersOfAnEventInOrder()
    {
        var events = new EventDispatcher();
        var calls = new List<string>();
        events.On<OrderShipped>(shipped => calls.Add($"mail {shipped.Reference}"));
        events.On<OrderShipped>(shipped => calls.Add($"invoice {shipped.Reference}"));
        events.On<DiscoveredOrderShipped>(_ => calls.Add("other"));

        Assert.True(new OrderShipped("A-42").Dispatch(events));
        Assert.Equal(["mail A-42", "invoice A-42"], calls);
    }

    [Fact]
    public void AnEventWithoutListenerIsDispatched()
    {
        Assert.True(new EventDispatcher().Dispatch(new OrderShipped("A-42")));
    }

    [Fact]
    public void APreventedEventStopsItsListenersAndIsAnnounced()
    {
        var events = new EventDispatcher();
        var calls = new List<string>();
        events.On<OrderShipped>(shipped => shipped.Prevent());
        events.On<OrderShipped>(_ => calls.Add("never"));
        events.On<PreventedEvent>(prevented => calls.Add($"prevented {((OrderShipped)prevented.Prevented).Reference}"));

        Assert.False(events.Dispatch(new OrderShipped("A-42")));
        Assert.Equal(["prevented A-42"], calls);
    }

    [Fact]
    public void ACustomEventIsListenedToByItsName()
    {
        var events = new EventDispatcher();
        object? received = null;
        events.On("stock.low", dispatched => received = ((CustomEvent)dispatched).Data);

        events.Dispatch(new CustomEvent("stock.low", 3));
        events.Dispatch("stock.low");

        Assert.Null(received);
        events.Dispatch(new CustomEvent("stock.low", 3));
        Assert.Equal(3, received);
    }

    [Fact]
    public void TheDefaultDispatcherRegistersTheDiscoveredListeners()
    {
        var events = EventDispatcher.WithDiscoveredListeners();
        var before = ShippingListener.Calls;

        new DiscoveredOrderShipped().Dispatch(events);

        Assert.Equal(before + 1, ShippingListener.Calls);
    }
}
