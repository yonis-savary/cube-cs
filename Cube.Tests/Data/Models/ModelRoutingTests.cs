using System.Text.Json;
using Cube.Data.Sql;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.Routing;

namespace Cube.Tests.Data.Models;

public sealed class AttachProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["agency"] = Param.Model<Agency>(),
        ["agency_id"] = Param.Exists<Agency>(nullable: true).Optional(),
    });
}

public sealed class ModelRoutingTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Theory]
    [InlineData("/products/1", StatusCode.Ok)]
    [InlineData("/products/2", StatusCode.NotFound)]
    [InlineData("/products/desk", StatusCode.NotFound)]
    public async Task ASlugTypedAsAModelIsFoundByItsPrimaryKey(string path, int status)
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        new Product { Name = "Desk" }.Save(database);

        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/products/{id}", (Request request, Product product) => product));

        var response = await Database.WithInstanceAsync(database, () => router.Route(new Request("GET", path)));

        Assert.Equal(status, response.Status);
        if (status == StatusCode.Ok)
            Assert.Equal("Desk", JsonDocument.Parse(response.Body!).RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public void ParamModelTurnsAKeyIntoItsModel()
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        var lyon = new Agency { Name = "Lyon" }.Save(database);

        Database.WithInstance(database, () =>
        {
            var valid = Request.FromRequest<AttachProductRequest>(new Request("POST", "/attach", post: new Dictionary<string, object?> { ["agency"] = lyon.Id, ["agency_id"] = lyon.Id }));
            var unknown = Request.FromRequest<AttachProductRequest>(new Request("POST", "/attach", post: new Dictionary<string, object?> { ["agency"] = 42, ["agency_id"] = 42 }));

            Assert.True(valid.IsValid());
            Assert.Equal("Lyon", valid.Validated<Agency>("agency")!.Name);
            Assert.Equal(lyon.Id, valid.Validated<long>("agency_id"));

            var errors = unknown.Validate().Children;
            Assert.Contains("agency must be a valid id in table agency, got 42", errors["agency"].Messages);
            Assert.True(errors.ContainsKey("agency_id"));
        });
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task ParamModelAndExistsReadTheDatabaseAsynchronously(string driver)
    {
        var database = databases.Get(driver);
        var lyon = new Agency { Name = "Lyon" }.Save(database);

        await Database.WithInstanceAsync(database, async () =>
        {
            var valid = Request.FromRequest<AttachProductRequest>(new Request("POST", "/attach", post: new Dictionary<string, object?> { ["agency"] = lyon.Id, ["agency_id"] = lyon.Id }));
            var unknown = Request.FromRequest<AttachProductRequest>(new Request("POST", "/attach", post: new Dictionary<string, object?> { ["agency"] = 4242, ["agency_id"] = 4242 }));

            Assert.True((await valid.ValidateAsync()).IsValid);
            Assert.Equal("Lyon", valid.Validated<Agency>("agency")!.Name);

            var errors = (await unknown.ValidateAsync()).Children;
            Assert.Contains("agency must be a valid id in table agency, got 4242", errors["agency"].Messages);
            Assert.True(errors.ContainsKey("agency_id"));
            return 0;
        });
    }
}
