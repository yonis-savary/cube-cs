using System.Text.Json;
using Cube.Core;
using Cube.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Queues;

public abstract class JobQueue
{
    volatile bool shouldStop;
    IQueueDriver? driver;

    public virtual string Name => GetType().FullName!;

    protected IQueueDriver Driver => driver ??= GetDriver();

    protected virtual IQueueDriver GetDriver() => QueueConfiguration.Resolve().Driver;

    public void Flush() => Driver.Flush(Name);

    public Task FlushAsync() => Driver.FlushAsync(Name);

    public abstract Task<bool> ProcessNext();

    public void Stop() => shouldStop = true;

    public async Task Loop(CancellationToken cancellation = default, Logger? logger = null, int concurrency = 1)
    {
        if (concurrency < 1)
            throw new ArgumentOutOfRangeException(nameof(concurrency), concurrency, $"The queue {Name} needs at least one worker");

        logger ??= Logger.Instance;
        var configuration = QueueConfiguration.Resolve();
        shouldStop = false;

        logger.LogInformation("Starting queue {Queue} with {Concurrency} worker(s)", Name, concurrency);
        await Task.WhenAll(Enumerable.Range(0, concurrency).Select(_ => Work(cancellation, logger, configuration)));
        logger.LogInformation("Stopped queue {Queue}", Name);
    }

    async Task Work(CancellationToken cancellation, Logger logger, QueueConfiguration configuration)
    {
        try
        {
            while (!shouldStop && !cancellation.IsCancellationRequested)
            {
                if (await TryProcessNext(logger, configuration) is { } delay)
                    await Task.Delay(delay, cancellation);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
    }

    async Task<TimeSpan?> TryProcessNext(Logger logger, QueueConfiguration configuration)
    {
        try
        {
            return await ProcessNextInItsOwnScope(logger) ? null : configuration.IdleDelay;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Caught an exception in the loop of {Queue}, resuming in {Delay}", Name, configuration.FailureDelay);
            return configuration.FailureDelay;
        }
    }

    private protected virtual Task<bool> ProcessNextInItsOwnScope(Logger logger) => Scope.RunAsync(() => BuildForOneItem().ProcessNext());

    // Built inside the scope of the item, so that its constructor receives that scope's components
    private protected JobQueue BuildForOneItem()
    {
        var queue = (JobQueue)Injector.Instance.Instanciate(GetType());
        queue.driver = Driver;
        return queue;
    }
}

public abstract class JobQueue<TItem> : JobQueue
{
    QueuedItem? currentItem;

    protected int Attempt => currentItem?.Attempt ?? 1;

    public abstract Task Handle(TItem item);

    protected virtual TimeSpan? OnError(Exception exception, TItem item) => null;

    public void Push(TItem item) => Driver.Push(Name, QueuedItem.Now(JsonSerializer.Serialize(item)));

    public void PushIn(TimeSpan delay, TItem item) => Driver.Push(Name, QueuedItem.In(delay, JsonSerializer.Serialize(item)));

    public Task PushAsync(TItem item) => Driver.PushAsync(Name, QueuedItem.Now(JsonSerializer.Serialize(item)));

    public Task PushInAsync(TimeSpan delay, TItem item) => Driver.PushAsync(Name, QueuedItem.In(delay, JsonSerializer.Serialize(item)));

    public override async Task<bool> ProcessNext() => await ProcessNext(null);

    public async Task<bool> ProcessNext(Logger? logger)
    {
        logger ??= Logger.Instance;
        return await Driver.NextAsync(Name) is { } queued && await Process(queued, logger);
    }

    private protected override async Task<bool> ProcessNextInItsOwnScope(Logger logger)
    {
        if (await Driver.NextAsync(Name) is not { } queued)
            return false;

        return await Scope.RunAsync(() => ((JobQueue<TItem>)BuildForOneItem()).Process(queued, logger));
    }

    async Task<bool> Process(QueuedItem queued, Logger logger)
    {
        if (!TryDeserialize(queued, logger, out var item))
            return false;

        currentItem = queued;
        try
        {
            await Handle(item);
            return true;
        }
        catch (RetryLater retry)
        {
            logger.LogInformation("Retrying an item of {Queue} in {Delay}, as it asked", Name, retry.Delay);
            await Driver.PushAsync(Name, queued.ToNextAttempt(retry.Delay));
            return false;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Caught an exception while processing an item of {Queue} (attempt {Attempt})", Name, queued.Attempt);
            if (OnError(exception, item) is { } delay)
                await Driver.PushAsync(Name, queued.ToNextAttempt(delay));

            return false;
        }
        finally
        {
            currentItem = null;
        }
    }

    // Its payload is not logged: it may hold personal data
    bool TryDeserialize(QueuedItem queued, Logger logger, out TItem item)
    {
        try
        {
            item = JsonSerializer.Deserialize<TItem>(queued.Payload)!;
            return true;
        }
        catch (JsonException exception)
        {
            logger.LogError(exception, "Dropped an item of {Queue} (attempt {Attempt}) whose payload is not a {Type}", Name, queued.Attempt, typeof(TItem).Name);
            item = default!;
            return false;
        }
    }
}
