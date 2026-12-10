using System.Runtime.CompilerServices;
using Cube.Core;
using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.Queues.Drivers;

public sealed class DatabaseQueueDriver(string table = "__cube_queue", Database? database = null) : IQueueDriver
{
    // Per database: one driver serves every database the ambient instance points to, a tenant's or a test's
    readonly ConditionalWeakTable<Database, object> readyDatabases = [];

    public string Table { get; } = table;

    Database Database => database ?? Database.Instance;

    public void CreateTableIfMissing() => SyncPath.Wait(CreateTableIfMissing(false));

    public void Push(string queue, QueuedItem item) => SyncPath.Wait(PushCore(false, queue, item));

    public Task PushAsync(string queue, QueuedItem item) => PushCore(true, queue, item).AsTask();

    public QueuedItem? Next(string queue) => SyncPath.Result(NextCore(false, queue));

    public Task<QueuedItem?> NextAsync(string queue) => NextCore(true, queue).AsTask();

    public void Flush(string queue) => SyncPath.Wait(FlushCore(false, queue));

    public Task FlushAsync(string queue) => FlushCore(true, queue).AsTask();

    async ValueTask CreateTableIfMissing(bool async)
    {
        var current = Database;
        if (readyDatabases.TryGetValue(current, out _))
            return;

        // Created once per database: the plan stays synchronous, like the migrations it serves
        var isMissing = async ? !await current.HasTableAsync(Table) : current.MissingTable(Table);
        if (isMissing)
            Plan.ForDatabase(current).Create(Table, [
                ModelField.Id(),
                ModelField.String("queue", 255).NotNull(),
                ModelField.String("payload").NotNull(),
                ModelField.Integer("attempt").NotNull(),
                ModelField.Decimal("available_at", 20, 0).NotNull(),
            ]);

        readyDatabases.AddOrUpdate(current, true);
    }

    async ValueTask PushCore(bool async, string queue, QueuedItem item)
    {
        await CreateTableIfMissing(async);
        await Query.Insert(Table)
            .InsertField("queue", "payload", "attempt", "available_at")
            .Values([queue, item.Payload, item.Attempt, item.AvailableAt.ToUnixTimeMilliseconds()])
            .ExecuteCore(async, Database, default);
    }

    // The worker whose DELETE removes the row owns the item; a worker losing that race tries the next one
    async ValueTask<QueuedItem?> NextCore(bool async, string queue)
    {
        await CreateTableIfMissing(async);
        while (true)
        {
            var candidates = await Query.Select(Table)
                .Where("queue", queue)
                .Where("available_at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "<=")
                .Order("available_at", "ASC")
                .Order("id", "ASC")
                .WithLimit(1)
                .FetchCore(async, Database, default);

            if (candidates.FirstOrDefault() is not { } candidate)
                return null;
            if (await Query.Delete(Table).Where("id", candidate.Get("id")).ExecuteCore(async, Database, default) > 0)
                return Restore(candidate);
        }
    }

    static QueuedItem Restore(Row candidate) =>
        new(
            (string)candidate.Get("payload")!,
            Convert.ToInt32(candidate.Get("attempt"), System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(candidate.Get("available_at"), System.Globalization.CultureInfo.InvariantCulture)));

    async ValueTask FlushCore(bool async, string queue)
    {
        await CreateTableIfMissing(async);
        await Query.Delete(Table).Where("queue", queue).ExecuteCore(async, Database, default);
    }
}
