using Cube.Data.Sql;

namespace Cube.Tests.Data.Sql;

public sealed class DatabaseTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void RunsParameterizedQueries(string driver)
    {
        var database = databases.Get(driver);

        Assert.Equal(1, database.Exec("INSERT INTO agency (name, city) VALUES ({}, {})", "O'Brien & Sons", "Dublin"));
        var rows = database.Query("SELECT name, city FROM agency WHERE city = {}", "Dublin");

        Assert.Single(rows);
        Assert.Equal("O'Brien & Sons", rows[0]["name"]);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AValueCannotInjectSql(string driver)
    {
        var database = databases.Get(driver);
        database.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");

        var rows = database.Query("SELECT * FROM agency WHERE name = {}", "x' OR '1'='1");

        Assert.Empty(rows);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ExpandsAListIntoAnInCondition(string driver)
    {
        var database = databases.Get(driver);
        foreach (var name in new[] { "Lyon", "Nantes", "Lille" })
            database.Exec("INSERT INTO agency (name) VALUES ({})", name);

        var rows = database.Query("SELECT name FROM agency WHERE name IN {} ORDER BY name", [new[] { "Lille", "Lyon" }]);

        Assert.Equal(["Lille", "Lyon"], rows.Select(row => row["name"]));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void CommitsATransaction(string driver)
    {
        var database = databases.Get(driver);

        var name = database.Transaction(transaction =>
        {
            transaction.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");
            Assert.True(transaction.IsInTransaction);
            return "Lyon";
        });

        Assert.False(database.IsInTransaction);
        Assert.Equal(name, database.Query("SELECT name FROM agency").Single()["name"]);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void RollsBackATransactionThatThrows(string driver)
    {
        var database = databases.Get(driver);

        Assert.Throws<InvalidOperationException>(() => database.Transaction(transaction =>
        {
            transaction.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");
            throw new InvalidOperationException("Payment refused");
        }));

        Assert.Empty(database.Query("SELECT * FROM agency"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ANestedTransactionRollsBackToItsSavepointOnly(string driver)
    {
        var database = databases.Get(driver);

        database.Transaction(outer =>
        {
            outer.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");
            var nested = outer.SafeTransaction(inner =>
            {
                inner.Exec("INSERT INTO agency (name) VALUES ({})", "Nantes");
                throw new InvalidOperationException("Nantes is closed");
            });

            Assert.False(nested.IsSuccessful);
            Assert.Equal("Nantes is closed", nested.Exception!.Message);
        });

        Assert.Equal(["Lyon"], database.Query("SELECT name FROM agency").Select(row => row["name"]));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ASafeTransactionCarriesItsValue(string driver)
    {
        var database = databases.Get(driver);

        var result = database.SafeTransaction(transaction => transaction.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon"));

        Assert.True(result.IsSuccessful);
        Assert.Equal(1, result.Value);
        Assert.Null(result.Exception);
    }

    [Theory]
    [InlineData(DatabaseDrivers.MySql)]
    [InlineData(DatabaseDrivers.Postgres)]
    public async Task AnotherAsyncFlowDoesNotSeeAnUncommittedTransaction(string driver)
    {
        var database = databases.Get(driver);
        using var inserted = new ManualResetEventSlim();
        using var checkedOutside = new ManualResetEventSlim();

        var outside = Task.Run(() =>
        {
            Assert.True(inserted.Wait(TimeSpan.FromSeconds(10)));
            var count = database.Query("SELECT * FROM agency").Count;
            checkedOutside.Set();
            return count;
        }, TestContext.Current.CancellationToken);

        database.Transaction(transaction =>
        {
            transaction.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");
            inserted.Set();
            Assert.True(checkedOutside.Wait(TimeSpan.FromSeconds(10)));
            Assert.Single(transaction.Query("SELECT * FROM agency"));
        });

        Assert.Equal(0, await outside);
        Assert.Single(database.Query("SELECT * FROM agency"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ADryRunWritesNothing(string driver)
    {
        var database = databases.Get(driver);

        var written = database.DryRun(() => database.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon"));

        Assert.Equal(0, written);
        Assert.False(database.IsDryRun);
        Assert.Empty(database.Query("SELECT * FROM agency"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void KnowsItsTablesAndFields(string driver)
    {
        var database = databases.Get(driver);

        Assert.True(database.HasTable("agency"));
        Assert.True(database.MissingTable("supplier"));
        Assert.True(database.HasField("agency", "city"));
        Assert.False(database.HasField("agency", "country"));
        Assert.True(database.DryRun(() => database.HasTable("agency")));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ReturnsTheIdOfAnInsertedRow(string driver)
    {
        var database = databases.Get(driver);
        database.Exec("INSERT INTO agency (name) VALUES ({})", "Lyon");

        var id = database.Insert(Query.Insert("agency").InsertField("name").Values(["Nantes"]).Build(database), "id");

        Assert.Equal(2L, Convert.ToInt64(id));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void RunsAQueryObject(string driver)
    {
        var database = databases.Get(driver);
        foreach (var name in new[] { "Lyon", "Nantes", "Lille" })
            Query.Insert("agency").InsertField("name", "city").Values([name, name == "Lyon" ? null : "North"]).Execute(database);

        var updated = Query.Update("agency").Set("city", "West").Where("name", "Nantes").Execute(database);
        var deleted = Query.Delete("agency").Where("city", null).Execute(database);

        Assert.Equal(1, updated);
        Assert.Equal(1, deleted);
        Assert.Equal(2, Query.Select("agency").Count(database));
        Assert.True(Query.Select("agency").Where("city", "West").Exists(database));
        Assert.Equal("Lille", Query.Select("agency").Order("name", "ASC").First(database)!.Get("name"));
    }

    [Fact]
    public void FailsOnAnUnknownDriver()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new Database("oracle"));
        Assert.Contains("oracle", exception.Message);
    }

    [Fact]
    public void OpensASqliteFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"cube-{Guid.NewGuid():N}.sqlite");
        try
        {
            using (var database = new Database(DatabaseDrivers.Sqlite, file))
                database.Exec("CREATE TABLE note (body TEXT)");

            Assert.True(File.Exists(file));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(file);
        }
    }
}
