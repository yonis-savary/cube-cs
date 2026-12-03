using Cube.Data.Sql;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Security;
using Cube.Tests.Data;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Security;

public sealed class BearerAuthenticationTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("Basic YWRhOnNlY3JldA==", null)]
    [InlineData("Bearer", "")]
    [InlineData("Bearer   ada-token  ", "ada-token")]
    [InlineData("bearer ada-token", "ada-token")]
    [InlineData("Bearerada-token", null)]
    public void ReadsTheTokenOfTheAuthorizationHeader(string? header, string? token)
    {
        var request = new Request("GET", "/", headers: header is null ? null : new Dictionary<string, string> { ["Authorization"] = header });

        Assert.Equal(token, BearerAuthentication.TokenOf(request));
    }

    [Theory]
    [InlineData(null, 200, "guest")]
    [InlineData("Bearer ada-token", 200, "ada")]
    [InlineData("Bearer stolen", 401, null)]
    [InlineData("Bearer ", 401, null)]
    [InlineData("Basic YWRhOnNlY3JldA==", 200, "guest")]
    public async Task AuthenticatesARouteByItsBearerToken(string? header, int status, string? login)
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        Customer.CreateTable(database);
        new Customer { Email = "ada@shop.test", Login = "ada", ApiToken = "ada-token" }.Save(database);

        var authentication = new Authentication(new AuthenticationConfiguration(new TokenAuthentication()), new Session(new SessionConfiguration(store: new MemorySessionStore())));
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/me", () => authentication.IsLogged() ? authentication.User<Customer>().Login : "guest", [typeof(BearerAuthentication)]));
        var request = new Request("GET", "/me", headers: header is null ? null : new Dictionary<string, string> { ["Authorization"] = header });

        var response = await Database.WithInstanceAsync(database, () => Authentication.WithInstanceAsync(authentication, () => router.Route(request)));

        Assert.Equal(status, response.Status);
        if (login is not null)
            Assert.Equal($"\"{login}\"", response.Body);
        else
            Assert.Equal("Bearer error=\"invalid_token\"", response.GetHeader("WWW-Authenticate"));
    }
}
