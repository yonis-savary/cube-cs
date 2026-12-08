[← Schedules](./27-schedules.md) · [Contents](./README.md) · [Websockets →](./29-websockets.md)

# Queues

A queue is a class extending `JobQueue<TItem>`: its items are stored as JSON and handed to
`Handle()`. Inject it where items are produced:

```csharp
public sealed record InvoiceToSend(long InvoiceId, string Email);

public sealed class SendInvoices(Mailer mailer) : JobQueue<InvoiceToSend>
{
    public override async Task Handle(InvoiceToSend item)
    {
        if (!mailer.IsReady)
            throw new RetryLater(TimeSpan.FromMinutes(1));      // pushed back, Attempt + 1

        await mailer.Send(item.Email, item.InvoiceId);
    }

    // A failed item is dropped, unless this answers a delay before retrying it
    protected override TimeSpan? OnError(Exception exception, InvoiceToSend item) =>
        Attempt < 3 ? TimeSpan.FromSeconds(30) : null;
}

public Response Store(StoreInvoiceRequest request, SendInvoices queue)
{
    queue.Push(new InvoiceToSend(42, "ada@shop.test"));
    queue.PushIn(TimeSpan.FromDays(1), new InvoiceToSend(42, "ada@shop.test"));
    return Response.Created();
}
```

`php do cube:queue` becomes `./App cube:queue -q SendInvoices`: it processes items until `SIGTERM`
or Ctrl+C, finishing the current one first; the web process can run it too, see
[In the web process](./28-queues.md#in-the-web-process). `--flush` deletes every item. `ProcessNext()`,
`Loop()`, `Stop()` and `Flush()` do the same from code.

## When an item cannot be processed

| Failure | What the queue does |
|---|---|
| `Handle()` throws `RetryLater(delay)` | pushes the item back for `delay`, `Attempt` + 1 |
| `Handle()` throws anything else | logs a warning, then drops the item unless `OnError()` answers a delay |
| the payload no longer reads as `TItem`, its shape having changed between two deployments | logs an error naming the queue, without the payload, and drops the item |
| the driver throws, Redis or the database being down | `Loop()` logs an error and goes on after `QueueConfiguration.FailureDelay`, 5 seconds by default |

Change the shape of `TItem` in a way that still reads the items already queued, a new property
being optional, or empty the queue before deploying.

## Drivers

The driver comes from `QueueConfiguration(driver)`, or from `GetDriver()` overridden by one queue:

| Driver | Stores items | Shared between processes |
|---|---|---|
| `MemoryQueueDriver.Instance` (default) | in the process | no: only a worker of the same process sees them |
| `new DatabaseQueueDriver()` | in a `__cube_queue` table, created on first use | yes |
| `new RedisQueueDriver(host, port, password)` | in a Redis list, delayed items in a sorted set | yes |

`QueueConfiguration(driver, idleDelay, failureDelay)` also sets how long `Loop()` waits when the
queue is empty (`idleDelay`, 50 ms) and after a failure of the driver (`failureDelay`, 5 seconds).

The memory driver suits tests and work done within one process. A worker run by `cube:queue`
needs the database or Redis driver. `RedisQueueDriver` reads `QUEUE_REDIS_HOST` (`redis`) and
`QUEUE_REDIS_PASSWORD` when not given, and connects on first use.

`PushAsync()`, `PushInAsync()` and `FlushAsync()` push without holding a thread, which a route
should prefer; the worker takes and retries items asynchronously. A driver of your own implements
`Push`, `Next` and `Flush`; `PushAsync`, `NextAsync` and `FlushAsync` default to them.

## In the web process

A deployment with one container can run its workers and its scheduler next to Kestrel instead of
through `cube:queue` and a crontab. Nothing runs there unless `WebProcessRunnersConfiguration` says so:

```csharp
new WebProcessRunnersConfiguration(queues: [typeof(SendInvoices), typeof(ArchiveOrders)], scheduler: true);
```

| Runner | Does |
|---|---|
| `QueueRunner`, one per queue | runs `Loop()` until the server stops, the current item being finished first; a failure of the driver is logged and the loop goes on 5 seconds later |
| `SchedulerRunner` | wakes at the start of each minute and does what `routine:launch` does, each task in its own process |

Every web instance runs the configured runners. Workers share a queue as `cube:queue` processes do,
which needs the database or Redis driver. The scheduler claims each minute in the `Cache` before
launching it, so with several instances and a shared cache (`RedisCacheDriver`) only one launches
the tasks of a minute; with the memory cache, each instance launches its own. Keep the crontab line
off a server whose web process already runs the scheduler.

[← Schedules](./27-schedules.md) · [Contents](./README.md) · [Websockets →](./29-websockets.md)
