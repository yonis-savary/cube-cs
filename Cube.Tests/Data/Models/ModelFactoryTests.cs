using Bogus;
using Cube.Data.Models;
using Cube.Data.Sql;

namespace Cube.Tests.Data.Models;

public sealed class AgencyFactory : ModelFactory<Agency>
{
    protected override IReadOnlyDictionary<string, object?> Definition(Faker faker) =>
        new Dictionary<string, object?> { ["city"] = faker.PickRandom("Lyon", "Nantes", "Lille") };
}

public sealed class ModelFactoryTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Fact]
    public void MakesAnUnsavedModelWithEveryField()
    {
        var product = Product.Factory().Make();

        Assert.False(product.IsPersisted);
        Assert.True(product.Id is >= 1 and <= 1000);
        Assert.InRange(product.Name.Length, 1, 100);
        Assert.InRange(product.Price!.Value, 0, 99_999_999.99m);
        Assert.Equal(Math.Round(product.Price.Value, 2), product.Price.Value);
        Assert.InRange(product.ReleaseDate!.Value, new DateOnly(2000, 1, 1), new DateOnly(2030, 12, 31));
        Assert.Equal(0, product.CreatedAt!.Value.Millisecond);
        Assert.IsType<Dictionary<string, object?>>(product.Metadata);
        Assert.NotNull(product.AgencyId);
    }

    [Fact]
    public void ASeedMakesTheSameValues()
    {
        var first = Product.Factory().WithSeed(42).MakeMany(3);
        var second = Product.Factory().WithSeed(42).MakeMany(3);

        Assert.Equal(first.Select(product => product.ToDictionary()), second.Select(product => product.ToDictionary()));
        Assert.NotEqual(first[0].Name, first[1].Name);
    }

    [Fact]
    public void UsesTheDiscoveredFactoryOfAModelAndItsOverrides()
    {
        var agency = Agency.Factory().Make(new Dictionary<string, object?> { ["name"] = "Head office" });

        Assert.IsType<AgencyFactory>(Agency.Factory());
        Assert.Equal("Head office", agency.Name);
        Assert.Contains(agency.City, new[] { "Lyon", "Nantes", "Lille" });
    }

    [Fact]
    public void MakesTheRelationsAskedFor()
    {
        var product = Product.Factory().With("agency").Make();
        var agency = Agency.Factory().With("products.agency").Make();

        Assert.Equal(product.Agency.Value!.Id, product.AgencyId);
        var listed = Assert.Single(agency.Products.Values);
        Assert.Equal(agency.Id, listed.AgencyId);
        Assert.False(listed.Agency.IsLoaded);
    }

    [Fact]
    public void RefusesAnUnknownRelation()
    {
        Assert.Throws<ArgumentException>(() => Product.Factory().With("supplier").Make());
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void CreatesSavedModelsAndTheRowsTheyReference(string driver)
    {
        var database = databases.Get(driver);

        var products = Product.Factory().CreateMany(2, database: database);

        Assert.All(products, product => Assert.True(product.IsPersisted));
        Assert.Equal([1L, 2L], products.Select(product => product.Id));
        Assert.Equal(2, Model<Agency>.Select().Count(database));
        Assert.All(products, product => Assert.NotNull(Product.Find(product.Id, ["agency"], database)!.Agency.Value));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void CreatesTheDependentRelationsAfterTheirOwner(string driver)
    {
        var database = databases.Get(driver);

        var agency = Agency.Factory().With("products").Create(database: database);

        var saved = Agency.Find(agency.Id, ["products"], database)!;
        Assert.Equal(agency.Id, Assert.Single(saved.Products.Values).AgencyId);
    }
}
