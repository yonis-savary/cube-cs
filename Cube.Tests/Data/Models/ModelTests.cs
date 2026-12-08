using System.Text.Json;
using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Web.Http;

namespace Cube.Tests.Data.Models;

public sealed class ModelTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void SavesAndReadsBackEveryFieldType(string driver)
    {
        var database = databases.Get(driver);
        var createdAt = new DateTime(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc);

        var saved = new Product
        {
            Name = "Desk",
            Price = 120.5m,
            ReleaseDate = new DateOnly(2026, 4, 15),
            CreatedAt = createdAt,
            Metadata = new Dictionary<string, object?> { ["color"] = "oak", ["sizes"] = new List<object?> { 120L, 140L } },
        }.Save(database);

        Assert.True(saved.IsPersisted);
        Assert.Equal(1, saved.Id);

        var found = Product.Find(saved.Id, database: database)!;
        Assert.Equal("Desk", found.Name);
        Assert.Equal(120.5m, found.Price);
        Assert.True(found.InStock);
        Assert.Equal(new DateOnly(2026, 4, 15), found.ReleaseDate);
        Assert.Equal(createdAt, found.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, found.CreatedAt!.Value.Kind);
        var metadata = Assert.IsType<Dictionary<string, object?>>(found.Metadata);
        Assert.Equal("oak", metadata["color"]);
        Assert.Equal([120L, 140L], (List<object?>)metadata["sizes"]!);
        Assert.Null(found.AgencyId);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void SavesOnlyTheFieldsThatChanged(string driver)
    {
        var database = databases.Get(driver);
        var product = new Product { Name = "Desk", Price = 100m }.Save(database);
        database.Exec("UPDATE product SET price = {} WHERE id = {}", 80m, product.Id);

        product.Name = "Standing desk";
        product.Save(database);

        var found = Product.Find(product.Id, database: database)!;
        Assert.Equal("Standing desk", found.Name);
        Assert.Equal(80m, found.Price);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void DestroysItsOwnRowOnly(string driver)
    {
        var database = databases.Get(driver);
        var desk = new Product { Name = "Desk" }.Save(database);
        new Product { Name = "Chair" }.Save(database);

        desk.Destroy(database);

        Assert.False(desk.IsPersisted);
        Assert.False(Product.Exists(desk.Id, database));
        Assert.Equal(["Chair"], Product.Select().Fetch(database).Select(product => product.Name));
        Assert.Throws<InvalidOperationException>(() => desk.Reload(database));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void FindsOrCreates(string driver)
    {
        var database = databases.Get(driver);
        var conditions = new Dictionary<string, object?> { ["name"] = "Lyon" };

        var first = Agency.FindOrCreate(conditions, out var created, new Dictionary<string, object?> { ["city"] = "Lyon" }, database: database);
        var second = Agency.FindOrCreate(conditions, out var createdAgain, new Dictionary<string, object?> { ["city"] = "Villeurbanne" }, database: database);

        Assert.True(created);
        Assert.False(createdAgain);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("Villeurbanne", Agency.Find(first.Id, database: database)!.City);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void WritesRowsFromDictionaries(string driver)
    {
        var database = databases.Get(driver);
        var lyon = Agency.InsertRow(new Dictionary<string, object?> { ["name"] = "Lyon", ["unknown"] = "ignored" }, database);
        Agency.InsertRow(new Dictionary<string, object?> { ["name"] = "Nantes", ["city"] = "Nantes" }, database);

        var updated = Agency.UpdateRow(lyon.Id, new Dictionary<string, object?> { ["city"] = "Lyon" }, database)!;
        var deleted = Agency.DeleteWhere(new Dictionary<string, object?> { ["city"] = "Nantes" }, database);

        Assert.Equal("Lyon", updated.City);
        Assert.Equal(["Nantes"], deleted.Select(agency => agency.Name));
        Assert.Equal(lyon.Id, Agency.Last(database: database)!.Id);
        Assert.True(Agency.ExistsWhere(new Dictionary<string, object?> { ["city"] = "Lyon" }, database));
        Assert.Equal("Lyon", Agency.DeleteId(lyon.Id, database)!.Name);
        Assert.Null(Agency.Last(database: database));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void JoinsAHasOneAndDropsTheMissingOnes(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Agency { Name = "Lyon" }.Save(database);
        new Product { Name = "Desk", AgencyId = lyon.Id }.Save(database);
        new Product { Name = "Chair" }.Save(database);

        var products = Product.Select("agency").Order("name", "ASC").Fetch(database);

        Assert.True(products[0].Agency.IsLoaded);
        Assert.Null(products[0].Agency.Value);
        Assert.Equal("Lyon", products[1].Agency.Value!.Name);
        Assert.True(products[1].Agency.Value!.IsPersisted);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ResolvesAHasManyInOneQuery(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Agency { Name = "Lyon" }.Save(database);
        new Agency { Name = "Nantes" }.Save(database);
        new Product { Name = "Desk", AgencyId = lyon.Id }.Save(database);
        new Product { Name = "Chair", AgencyId = lyon.Id }.Save(database);

        var agencies = Agency.Select("products").Order("name", "ASC").Fetch(database);

        Assert.Equal(["Chair", "Desk"], agencies[0].Products.Values.Select(product => product.Name).Order());
        Assert.Empty(agencies[1].Products.Values);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ResolvesAHasManyBehindAHasOne(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Agency { Name = "Lyon" }.Save(database);
        var desk = new Product { Name = "Desk", AgencyId = lyon.Id }.Save(database);
        new Product { Name = "Chair", AgencyId = lyon.Id }.Save(database);

        var found = Product.Find(desk.Id, ["agency.products"], database)!;

        Assert.True(found.IsLoaded("agency.products"));
        Assert.Equal(2, found.Agency.Value!.Products.Values.Count);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void LoadsRelationsAfterTheFact(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Agency { Name = "Lyon" }.Save(database);
        var desk = new Product { Name = "Desk", AgencyId = lyon.Id }.Save(database);

        var product = Product.Find(desk.Id, database: database)!;
        Assert.False(product.IsLoaded("agency"));
        Assert.Throws<InvalidOperationException>(() => product.Agency.Value);

        product.Load(["agency.products"], database);
        Assert.Equal("Lyon", product.Agency.Value!.Name);
        Assert.Equal(["Desk"], product.Agency.Value.Products.Values.Select(item => item.Name));

        database.Exec("UPDATE agency SET name = {}", "Lyon HQ");
        product.LoadMissing(["agency"], database);
        Assert.Equal("Lyon", product.Agency.Value.Name);
        product.Load(["agency"], database);
        Assert.Equal("Lyon HQ", product.Agency.Value!.Name);
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void SavesTheModelsBoundToAHasMany(string driver)
    {
        var database = databases.Get(driver);
        var agency = Agency.FromDictionary(new Dictionary<string, object?>
        {
            ["name"] = "Lyon",
            ["products"] = new List<object?>
            {
                new Dictionary<string, object?> { ["name"] = "Desk" },
                new Dictionary<string, object?> { ["name"] = "Chair" },
            },
        });

        agency.Save(database);

        var products = Product.Select().Where("agency_id", agency.Id).Fetch(database);
        Assert.Equal(2, products.Count);
        Assert.All(agency.Products.Values, product => Assert.True(product.IsPersisted));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ReplicatesIntoANewRow(string driver)
    {
        var database = databases.Get(driver);
        var desk = new Product { Name = "Desk", Price = 50m }.Save(database);

        var copy = desk.Replicate();
        Assert.False(copy.Data.ContainsKey("id"));
        copy.Save(database);

        Assert.NotEqual(desk.Id, copy.Id);
        Assert.Equal(2, Product.Select().Count(database));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void ReadsRawRowsFromAQuery(string driver)
    {
        var database = databases.Get(driver);
        new Agency { Name = "Lyon", City = "Lyon" }.Save(database);

        var row = Query.Select("agency").Where("name", "Lyon").First(database)!;

        Assert.IsType<Row>(row);
        Assert.Equal("Lyon", row.Get("city"));
    }

    [Fact]
    public void WritesItsFieldsAndRelationsAsJson()
    {
        var product = Product.FromDictionary(new Dictionary<string, object?>
        {
            ["id"] = 4,
            ["name"] = "Desk",
            ["price"] = "120.50",
            ["release_date"] = "2026-04-15",
            ["created_at"] = "2026-03-01 09:30:00",
            ["agency"] = new Dictionary<string, object?> { ["id"] = 2, ["name"] = "Lyon" },
        });

        var json = JsonDocument.Parse(Response.Json(product).Body!).RootElement;

        Assert.Equal(4, json.GetProperty("id").GetInt64());
        Assert.Equal("120.50", json.GetProperty("price").GetString());
        Assert.Equal("2026-04-15", json.GetProperty("release_date").GetString());
        Assert.Equal("2026-03-01T09:30:00+00:00", json.GetProperty("created_at").GetString());
        Assert.Equal("Lyon", json.GetProperty("agency").GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(120, "120.00")]
    [InlineData(12.5, "12.50")]
    [InlineData(0.125, "0.13")]
    public void WritesADecimalWithTheScaleOfItsField(double stored, string written)
    {
        var product = Product.FromDictionary(new Dictionary<string, object?> { ["name"] = "Desk", ["price"] = stored });

        var json = JsonDocument.Parse(Response.Json(product).Body!).RootElement;

        Assert.Equal(written, json.GetProperty("price").GetString());
    }

    [Fact]
    public void RefusesAnUnknownField()
    {
        var product = new Product();

        Assert.Throws<ArgumentException>(() => product.Set("colour", "red"));
        Assert.Throws<ArgumentException>(() => product.Get("colour"));
        product.Merge(new Dictionary<string, object?> { ["colour"] = "red", ["name"] = "Desk" });
        Assert.Equal("Desk", product.Name);
    }

    [Fact]
    public void ConvertsAssignedValuesToTheFieldType()
    {
        var product = new Product();

        product.Set("price", "12.30");
        product.Set("in_stock", "off");
        product.Set("agency_id", "7");

        Assert.Equal(12.30m, product.Price);
        Assert.False(product.InStock);
        Assert.Equal(7, product.AgencyId);
        Assert.Throws<FormatException>(() => product.Set("release_date", "15/04/2026"));
    }

    [Fact]
    public void ValidatesAndBuildsAModelFromARequest()
    {
        var request = new Request("POST", "/products", post: new Dictionary<string, object?>
        {
            ["id"] = 99,
            ["name"] = "Desk",
            ["price"] = "120.50",
            ["agency"] = new Dictionary<string, object?> { ["name"] = "Lyon" },
        });

        var product = Product.FromRequest(request, new Dictionary<string, object?> { ["in_stock"] = false }, relations: ["agency"]);

        Assert.False(product.Data.ContainsKey("id"));
        Assert.Equal(120.50m, product.Price);
        Assert.False(product.InStock);
        Assert.Equal("Lyon", product.Agency.Value!.Name);
        Assert.False(product.IsPersisted);
    }

    [Fact]
    public void IgnoresTheRelationsARequestWasNotAllowedToFill()
    {
        var request = new Request("POST", "/products", post: new Dictionary<string, object?>
        {
            ["name"] = "Desk",
            ["price"] = "120.50",
            ["agency"] = new Dictionary<string, object?> { ["name"] = "Lyon" },
        });

        var product = Product.FromRequest(request);

        Assert.Equal("Desk", product.Name);
        Assert.False(product.IsLoaded("agency"));
    }

    [Fact]
    public void ForbidsTheFieldsOfAnAllowedRelation()
    {
        var request = new Request("POST", "/products", post: new Dictionary<string, object?>
        {
            ["name"] = "Desk",
            ["price"] = "120.50",
            ["agency"] = new Dictionary<string, object?> { ["name"] = "Lyon", ["city"] = "Paris" },
        });

        var product = Product.FromRequest(request, forbidden: ["agency.city"], relations: ["agency"]);

        Assert.Equal("Lyon", product.Agency.Value!.Name);
        Assert.False(product.Agency.Value.Data.ContainsKey("city"));
    }

    [Fact]
    public void AnUnknownRelationIsRefused() =>
        Assert.Throws<ArgumentException>(() => Product.ToObjectParam(relations: ["supplier"]));

    [Fact]
    public void DescribesItsShapeAsARule()
    {
        var rule = Product.ToObjectParam();

        var missingName = rule.Validate(new Dictionary<string, object?> { ["price"] = "3" });
        var wrongDate = rule.Validate(new Dictionary<string, object?> { ["name"] = "Desk", ["release_date"] = "tomorrow" });

        Assert.True(missingName.Children.ContainsKey("name"));
        Assert.True(wrongDate.Children.ContainsKey("release_date"));
        Assert.False(rule.Rules.ContainsKey("id"));
        Assert.True(rule.Rules["in_stock"].IsOptional);
        Assert.False(rule.Rules.ContainsKey("agency"));
        Assert.True(Product.ToObjectParam(relations: ["agency"]).Rules.ContainsKey("agency"));
        Assert.Throws<InvalidOperationException>(() => Product.FromRequest(new Request("POST", "/products")));
    }
}
