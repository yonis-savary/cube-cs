using Cube.Data.Sql;

namespace Cube.Tests.Data.Sql;

public sealed class DatabaseAsyncTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task RunsStatementsAsynchronously(string driver)
    {
        var database = databases.Get(driver);

        Assert.Equal(1, await database.ExecAsync("INSERT INTO agency (name, city) VALUES ({}, {})", "Lyon", "Rhône"));
        var id = await database.InsertAsync(Query.Insert("agency").InsertField("name").Values(["Nantes"]).Build(database), "id", Cancellation);

        Assert.Equal(2L, Convert.ToInt64(id));
        Assert.Equal(2L, Convert.ToInt64(await database.ScalarAsync("SELECT COUNT(*) FROM agency")));
        Assert.Equal(["Lyon", "Nantes"], (await database.QueryAsync("SELECT name FROM agency ORDER BY name")).Select(row => row["name"]));
        Assert.Null(await database.ScalarAsync("SELECT city FROM agency WHERE name = {}", "Nantes"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task AnAsyncTransactionKeepsItsConnectionAcrossAwaits(string driver)
    {
        var database = databases.Get(driver);

        var name = await database.TransactionAsync(async transaction =>
        {
            await transaction.ExecAsync("INSERT INTO agency (name) VALUES ({})", "Lyon");
            await Task.Yield();

            Assert.True(transaction.IsInTransaction);
            Assert.Single(await transaction.QueryAsync("SELECT * FROM agency"));
            return "Lyon";
        }, Cancellation);

        Assert.False(database.IsInTransaction);
        Assert.Equal(name, (await database.QueryAsync("SELECT name FROM agency")).Single()["name"]);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task RollsBackAnAsyncTransactionThatThrows(string driver)
    {
        var database = databases.Get(driver);

        await Assert.ThrowsAsync<InvalidOperationException>(() => database.TransactionAsync(async transaction =>
        {
            await transaction.ExecAsync("INSERT INTO agency (name) VALUES ({})", "Lyon");
            await Task.Yield();
            throw new InvalidOperationException("Payment refused");
        }, Cancellation));

        Assert.Empty(await database.QueryAsync("SELECT * FROM agency"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task ANestedAsyncTransactionRollsBackToItsSavepointOnly(string driver)
    {
        var database = databases.Get(driver);

        await database.TransactionAsync(async outer =>
        {
            await outer.ExecAsync("INSERT INTO agency (name) VALUES ({})", "Lyon");
            await Assert.ThrowsAsync<InvalidOperationException>(() => outer.TransactionAsync(async inner =>
            {
                await inner.ExecAsync("INSERT INTO agency (name) VALUES ({})", "Nantes");
                throw new InvalidOperationException("Nantes is closed");
            }, Cancellation));
        }, Cancellation);

        Assert.Equal(["Lyon"], (await database.QueryAsync("SELECT name FROM agency")).Select(row => row["name"]));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task ADryRunStillReadsTheSchemaAsynchronously(string driver)
    {
        var database = databases.Get(driver);

        Assert.True(await database.HasTableAsync("agency", Cancellation));
        Assert.False(await database.HasTableAsync("supplier", Cancellation));
        Assert.True(await database.DryRun(() => database.HasTableAsync("agency", Cancellation)));
        Assert.Equal(0, await database.DryRun(() => database.ExecAsync("INSERT INTO agency (name) VALUES ({})", "Lyon")));
        Assert.Empty(await database.QueryAsync("SELECT * FROM agency"));
    }
}
