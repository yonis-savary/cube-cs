using Cube.Data.Sql;

namespace Cube.Tests.Data.Models;

public sealed class ModelAsyncTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task GoesThroughTheLifecycleOfAModel(string driver)
    {
        var database = databases.Get(driver);

        var desk = await new Product { Name = "Desk", Price = 120m }.SaveAsync(database, Cancellation);
        Assert.True(desk.InStock);                                        // reloaded with its default

        desk.Price = 99m;
        await desk.SaveAsync(database, Cancellation);
        Assert.Equal(99m, (await Product.FindAsync(desk.Id, database: database, cancellation: Cancellation))!.Price);

        await desk.PatchAsync(new Dictionary<string, object?> { ["name"] = "Large desk" }, database, Cancellation);
        await database.ExecAsync("UPDATE product SET price = {} WHERE id = {}", 80m, desk.Id);
        await desk.ReloadAsync(database, Cancellation);
        Assert.Equal(("Large desk", 80m), (desk.Name, desk.Price));

        await desk.DestroyAsync(database, Cancellation);
        Assert.False(await Product.ExistsAsync(desk.Id, database, Cancellation));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task ReadsAndWritesRowsAsynchronously(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Dictionary<string, object?> { ["name"] = "Lyon" };

        var (created, wasCreated) = await Agency.FindOrCreateAsync(lyon, database: database, cancellation: Cancellation);
        var (found, wasCreatedAgain) = await Agency.FindOrCreateAsync(lyon, new Dictionary<string, object?> { ["city"] = "Rhône" }, database: database, cancellation: Cancellation);
        await Agency.InsertRowAsync(new Dictionary<string, object?> { ["name"] = "Nantes" }, database, Cancellation);

        Assert.Equal((true, false, created.Id), (wasCreated, wasCreatedAgain, found.Id));
        Assert.Equal("Rhône", (await Agency.FindWhereAsync(lyon, database: database, cancellation: Cancellation))!.City);
        Assert.Equal("Nantes", (await Agency.LastAsync(database: database, cancellation: Cancellation))!.Name);
        Assert.Equal("Lille", (await Agency.UpdateRowAsync(created.Id, new Dictionary<string, object?> { ["name"] = "Lille" }, database, Cancellation))!.Name);
        Assert.Equal(2, await Agency.Select().CountAsync(database, Cancellation));
        Assert.True(await Agency.Select().Where("name", "Lille").ExistsAsync(database, Cancellation));
        Assert.True(await Agency.ExistsWhereAsync(new Dictionary<string, object?> { ["name"] = "Nantes" }, database, Cancellation));

        Assert.Single(await Agency.DeleteWhereAsync(new Dictionary<string, object?> { ["name"] = "Nantes" }, database, Cancellation));
        Assert.Equal("Lille", (await Agency.DeleteIdAsync(created.Id, database, Cancellation))!.Name);
        Assert.Empty(await Agency.Select().FetchAsync(database, Cancellation));
        Assert.Equal(0, await Query.Delete("agency").ExecuteAsync(database, Cancellation));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task LoadsRelationsAsynchronously(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Agency { Name = "Lyon" };
        lyon.Products.Bind(new Product { Name = "Desk" });
        lyon.Products.Bind(new Product { Name = "Chair" });
        await lyon.SaveAsync(database, Cancellation);                    // saves the bound products after their agency

        var eager = await Agency.Select("products").FirstAsync(database, Cancellation);
        var lazy = (await Agency.FindAsync(lyon.Id, database: database, cancellation: Cancellation))!;
        var desk = (await Product.FindWhereAsync(new Dictionary<string, object?> { ["name"] = "Desk" }, database: database, cancellation: Cancellation))!;

        Assert.Equal(["Chair", "Desk"], eager!.Products.Values.Select(product => product.Name).Order());
        Assert.Equal(2, (await lazy.Products.LoadAsync(database, Cancellation)).Count);
        Assert.Equal("Lyon", (await desk.Agency.LoadAsync(database, Cancellation))!.Name);
        Assert.Equal(2, (await lazy.LoadMissingAsync(["products.agency"], database, Cancellation)).Products.Values.Count(product => product.Agency.Value?.Name == "Lyon"));
        Assert.Equal(2, (await new Agency { Id = lyon.Id, Name = "Lyon" }.LoadAsync(["products"], database, Cancellation)).Products.Values.Count);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task ReadsAQueryByChunks(string driver)
    {
        var database = databases.Get(driver);
        foreach (var name in new[] { "Lyon", "Nantes", "Lille", "Brest", "Paris" })
            await new Agency { Name = name }.SaveAsync(database, Cancellation);

        var chunks = new List<int>();
        await Agency.Select().Order("name", "ASC").ChunkAsync(2, async agencies =>
        {
            await Task.Yield();
            chunks.Add(agencies.Count);
        }, database, Cancellation);

        Assert.Equal([2, 2, 1], chunks);
        Assert.Equal("Brest", (await Agency.Select().Order("name", "ASC").ToBunchAsync(database, Cancellation)).First()!.Name);
    }
}
