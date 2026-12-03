using Cube.Data.Sql;
using Cube.Env.Sessions.Stores;
using Cube.Tests.Data;

namespace Cube.Tests.Env.Sessions;

public sealed class DatabaseSessionStoreTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void CreatesItsTableOnFirstUse(string driver)
    {
        var database = databases.Get(driver);
        var store = new DatabaseSessionStore(database: database);

        Assert.Null(store.Read("unknown"));
        Assert.True(database.HasTable("__cube_session"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task ReadsWritesAndDestroysASessionAsynchronously(string driver)
    {
        var database = databases.Get(driver);
        var store = new DatabaseSessionStore(database: database);

        await store.CreateAsync("first", """{"cube":{"step":1}}""");

        Assert.True(await store.UpdateAsync("first", """{"cube":{"step":2}}"""));
        Assert.Equal("""{"cube":{"step":2}}""", await store.ReadAsync("first"));
        Assert.False(await store.UpdateAsync("unknown", "{}"));

        await store.DestroyAsync("first");
        Assert.Null(await store.ReadAsync("first"));
    }

    [Fact]
    public void CreatesItsTableInEachAmbientDatabase()
    {
        var store = new DatabaseSessionStore();
        using var first = new Database();
        using var second = new Database();

        Database.WithInstance(first, () => store.Create("first", "{}"));
        Database.WithInstance(second, () => store.Create("second", "{}"));

        Assert.Equal("{}", Database.WithInstance(second, () => store.Read("second")));
        Assert.Null(Database.WithInstance(first, () => store.Read("second")));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ReadsWritesAndDestroysASession(string driver)
    {
        var database = databases.Get(driver);
        var store = new DatabaseSessionStore(database: database);

        store.Create("first", """{"cube":{"step":1}}""");
        var updated = store.Update("first", """{"cube":{"step":2}}""");

        Assert.True(updated);
        Assert.Equal("""{"cube":{"step":2}}""", store.Read("first"));
        Assert.False(store.Update("unknown", "{}"));

        store.Destroy("first");
        Assert.Null(store.Read("first"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AnExpiredSessionIsRefusedThenPurged(string driver)
    {
        var database = databases.Get(driver);
        var store = new DatabaseSessionStore(database: database, lifetime: TimeSpan.FromMinutes(10));
        store.CreateTableIfMissing();
        var anHourAgo = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeSeconds();
        Query.Insert("__cube_session").InsertField("id", "payload", "updated_at").Values(["expired", "{}", anHourAgo]).Execute(database);

        Assert.Null(store.Read("expired"));
        Assert.False(store.Update("expired", "{}"));

        store.Create("fresh", "{}");
        Assert.Equal(["fresh"], Query.Select("__cube_session").Fetch(database).Select(row => row.Get("id")));
    }
}
