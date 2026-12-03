using System.Runtime.CompilerServices;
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

    public void CreateTableIfMissing()
    {
        var current = Database;
        if (readyDatabases.TryGetValue(current, out _))
            return;

        if (current.MissingTable(Table))
            Plan.ForDatabase(current).Create(Table, [
                ModelField.Id(),
                ModelField.String("queue", 255).NotNull(),
                ModelField.String("payload").NotNull(),
                ModelField.Integer("attempt").NotNull(),
                ModelField.Decimal("available_at", 20, 0).NotNull(),
            ]);

        readyDatabases.AddOrUpdate(current, true);
    }

    public void Push(string queue, QueuedItem item)
    {
        CreateTableIfMissing();
        Query.Insert(Table)
            .InsertField("queue", "payload", "attempt", "available_at")
            .Values([queue, item.Payload, item.Attempt, item.AvailableAt.ToUnixTimeMilliseconds()])
            .Execute(Database);
    }

    // The worker whose DELETE removes the row owns the item: two workers never process the same one
    public QueuedItem? Next(string queue)
    {
        CreateTableIfMissing();
        var candidate = Query.Select(Table)
            .Where("queue", queue)
            .Where("available_at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "<=")
            .Order("available_at", "ASC")
            .Order("id", "ASC")
            .First(Database);

        if (candidate is null)
            return null;
        if (Query.Delete(Table).Where("id", candidate.Get("id")).Execute(Database) == 0)
            return null;

        return new QueuedItem(
            (string)candidate.Get("payload")!,
            Convert.ToInt32(candidate.Get("attempt"), System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(candidate.Get("available_at"), System.Globalization.CultureInfo.InvariantCulture)));
    }

    public void Flush(string queue)
    {
        CreateTableIfMissing();
        Query.Delete(Table).Where("queue", queue).Execute(Database);
    }
}
