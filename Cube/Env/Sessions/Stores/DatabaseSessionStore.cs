using System.Runtime.CompilerServices;
using Cube.Core;
using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.Env.Sessions.Stores;

public sealed class DatabaseSessionStore(string table = "__cube_session", Database? database = null, TimeSpan? lifetime = null) : ISessionStore
{
    // Per database: one store serves every database the ambient instance points to, a tenant's or a test's
    readonly ConditionalWeakTable<Database, object> readyDatabases = [];

    public string Table { get; } = table;

    public TimeSpan Lifetime { get; } = lifetime ?? SessionConfiguration.DefaultLifetime;

    Database Database => database ?? Database.Instance;

    public void CreateTableIfMissing() => SyncPath.Wait(CreateTableIfMissing(false));

    public string? Read(string id) => SyncPath.Result(ReadCore(false, id));

    public Task<string?> ReadAsync(string id) => ReadCore(true, id).AsTask();

    public void Create(string id, string payload) => SyncPath.Wait(CreateCore(false, id, payload));

    public Task CreateAsync(string id, string payload) => CreateCore(true, id, payload).AsTask();

    public bool Update(string id, string payload) => SyncPath.Result(UpdateCore(false, id, payload));

    public Task<bool> UpdateAsync(string id, string payload) => UpdateCore(true, id, payload).AsTask();

    public void Destroy(string id) => SyncPath.Wait(DestroyCore(false, id));

    public Task DestroyAsync(string id) => DestroyCore(true, id).AsTask();

    async ValueTask CreateTableIfMissing(bool async)
    {
        var current = Database;
        if (readyDatabases.TryGetValue(current, out _))
            return;

        // Created once per database: the plan stays synchronous, like the migrations it serves
        var isMissing = async ? !await current.HasTableAsync(Table) : current.MissingTable(Table);
        if (isMissing)
            Plan.ForDatabase(current).Create(Table, [
                ModelField.String("id", 128).PrimaryKey(),
                ModelField.String("payload").NotNull(),
                ModelField.Integer("updated_at").NotNull(),
            ]);

        readyDatabases.AddOrUpdate(current, true);
    }

    async ValueTask<string?> ReadCore(bool async, string id)
    {
        await CreateTableIfMissing(async);
        var row = await WhereAlive(Query.Select(Table).SelectField("payload"), id).WithLimit(1).FetchCore(async, Database, default);
        return row.FirstOrDefault()?.Get("payload") as string;
    }

    async ValueTask CreateCore(bool async, string id, string payload)
    {
        await CreateTableIfMissing(async);
        await Query.Delete(Table).Where("updated_at", Now() - LifetimeInSeconds, "<").ExecuteCore(async, Database, default);
        await Query.Insert(Table).InsertField("id", "payload", "updated_at").Values([id, payload, Now()]).ExecuteCore(async, Database, default);
    }

    async ValueTask<bool> UpdateCore(bool async, string id, string payload)
    {
        await CreateTableIfMissing(async);
        return await WhereAlive(Query.Update(Table).Set("payload", payload).Set("updated_at", Now()), id).ExecuteCore(async, Database, default) > 0;
    }

    async ValueTask DestroyCore(bool async, string id)
    {
        await CreateTableIfMissing(async);
        await Query.Delete(Table).Where("id", id).ExecuteCore(async, Database, default);
    }

    long LifetimeInSeconds => (long)Lifetime.TotalSeconds;

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    Query<Row> WhereAlive(Query<Row> query, string id) =>
        query.Where("id", id).Where("updated_at", Now() - LifetimeInSeconds, ">=");
}
