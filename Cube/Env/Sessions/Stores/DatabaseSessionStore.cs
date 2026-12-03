using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.Env.Sessions.Stores;

public sealed class DatabaseSessionStore(string table = "__cube_session", Database? database = null, TimeSpan? lifetime = null) : ISessionStore
{
    volatile bool tableIsReady;

    public string Table { get; } = table;

    public TimeSpan Lifetime { get; } = lifetime ?? SessionConfiguration.DefaultLifetime;

    Database Database => database ?? Database.Instance;

    public void CreateTableIfMissing()
    {
        if (tableIsReady)
            return;

        if (Database.MissingTable(Table))
            Plan.ForDatabase(Database).Create(Table, [
                ModelField.String("id", 128).PrimaryKey(),
                ModelField.String("payload").NotNull(),
                ModelField.Integer("updated_at").NotNull(),
            ]);

        tableIsReady = true;
    }

    public string? Read(string id)
    {
        CreateTableIfMissing();
        return WhereAlive(Query.Select(Table).SelectField("payload"), id).First(Database)?.Get("payload") as string;
    }

    public void Create(string id, string payload)
    {
        CreateTableIfMissing();
        Query.Delete(Table).Where("updated_at", Now() - LifetimeInSeconds, "<").Execute(Database);
        Query.Insert(Table).InsertField("id", "payload", "updated_at").Values([id, payload, Now()]).Execute(Database);
    }

    public bool Update(string id, string payload)
    {
        CreateTableIfMissing();
        return WhereAlive(Query.Update(Table).Set("payload", payload).Set("updated_at", Now()), id).Execute(Database) > 0;
    }

    public void Destroy(string id)
    {
        CreateTableIfMissing();
        Query.Delete(Table).Where("id", id).Execute(Database);
    }

    long LifetimeInSeconds => (long)Lifetime.TotalSeconds;

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    Query<Row> WhereAlive(Query<Row> query, string id) =>
        query.Where("id", id).Where("updated_at", Now() - LifetimeInSeconds, ">=");
}
