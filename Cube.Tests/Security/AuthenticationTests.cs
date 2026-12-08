using Cube.Data.Sql;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Events;
using Cube.Security;
using Cube.Security.Events;
using Cube.Security.Providers;
using Cube.Tests.Data;

namespace Cube.Tests.Security;

public sealed class AuthenticationTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    static readonly PasswordAuthentication ByEmailOrLogin = new(typeof(Customer), ["email", "login"], "password");

    Database Seed(string driver)
    {
        var database = databases.Get(driver);
        Customer.CreateTable(database);
        new Customer { Email = "ada@shop.test", Login = "ada", Password = Customer.PhpHashOfCorrectHorse, ApiToken = "ada-token" }.Save(database);
        new Customer { Email = "bob@shop.test", Login = "bob", Password = Customer.PhpHashOfPepperSecretSaltedWithNaCl, Salt = "NaCl" }.Save(database);
        new Customer { Email = "eve@shop.test", Login = "eve", Password = "" }.Save(database);
        new Customer { Email = "mal@shop.test", Login = "mal", Password = "correct horse" }.Save(database);
        return database;
    }

    static Authentication AuthenticationWith(IAuthenticationProvider provider, Session? session = null) =>
        new(new AuthenticationConfiguration(provider), session ?? new Session(new SessionConfiguration(store: new MemorySessionStore())));

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public void AttemptLogsAUserInWithAPhpHash(string driver)
    {
        var database = Seed(driver);
        var authentication = AuthenticationWith(ByEmailOrLogin);

        var logged = Database.WithInstance(database, () => authentication.Attempt("ada@shop.test", "correct horse"));

        Assert.True(logged);
        Assert.True(authentication.IsLogged());
        Assert.Equal(1L, authentication.UserId());
        var user = authentication.User<Customer>();
        Assert.Equal(("ada", true), (user.Login, user.IsPersisted));
        Assert.False(user.Data.ContainsKey("password"));
    }

    [Theory]
    [InlineData("ada", "correct horse", true)]
    [InlineData("ada", "wrong horse", false)]
    [InlineData("ada", null, false)]
    [InlineData("nobody", "correct horse", false)]
    [InlineData("bob", "pepper-secret", true)]
    [InlineData("bob", "pepper-secretNaCl", false)]
    [InlineData("eve", "", false)]
    [InlineData("mal", "correct horse", false)]
    public void AttemptChecksTheCredentials(string login, string? password, bool expected)
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var provider = new PasswordAuthentication(typeof(Customer), ["email", "login"], "password", "salt");
        var authentication = AuthenticationWith(provider);

        Assert.Equal(expected, Database.WithInstance(database, () => authentication.Attempt(login, password)));
        Assert.Equal(expected, authentication.IsLogged());
    }

    [Fact]
    public void AHashMadeByTheFrameworkIsVerified()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        Database.WithInstance(database, () =>
        {
            var carl = new Customer { Email = "carl@shop.test", Login = "carl", Password = PasswordAuthentication.HashPassword("hunter2") }.Save();
            var authentication = AuthenticationWith(ByEmailOrLogin);

            Assert.True(authentication.Attempt("carl", "hunter2"));
            Assert.Equal(carl.Id, authentication.UserId());
        });
    }

    [Fact]
    public void LoginRegeneratesTheSessionIdAndLogoutForgetsTheUser()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var session = new Session(new SessionConfiguration(store: new MemorySessionStore()));
        var authentication = AuthenticationWith(ByEmailOrLogin, session);
        var anonymousId = session.Id;

        Database.WithInstance(database, () => Assert.True(authentication.LoginById(2L)));
        var loggedId = session.Id;
        authentication.Logout();

        Assert.NotEqual(anonymousId, loggedId);
        Assert.NotEqual(loggedId, session.Id);
        Assert.False(authentication.IsLogged());
        Assert.Null(authentication.UserId());
        Assert.Throws<InvalidOperationException>(() => authentication.User());
    }

    [Fact]
    public void TheLoggedUserIsReadBackFromAnotherRequest()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var configuration = new SessionConfiguration(store: new MemorySessionStore());
        var first = new Session(configuration);
        Database.WithInstance(database, () => AuthenticationWith(ByEmailOrLogin, first).Attempt("ada", "correct horse"));
        var cookie = Assert.Single(first.SaveInto(Cube.Web.Http.Response.Ok()).Cookies);

        var next = new Session(configuration, cookie.Value);
        var user = AuthenticationWith(ByEmailOrLogin, next).User<Customer>();

        Assert.Equal(("ada@shop.test", 1L), (user.Email, user.Id));
        Assert.False(user.Data.ContainsKey("password"));
    }

    [Theory]
    [MemberData(nameof(TestDatabases.Drivers), MemberType = typeof(TestDatabases))]
    public async Task TheAsyncTwinsReadTheUserAsynchronously(string driver)
    {
        var database = Seed(driver);
        var byPassword = AuthenticationWith(ByEmailOrLogin);
        var byId = AuthenticationWith(ByEmailOrLogin);
        var byToken = AuthenticationWith(new TokenAuthentication());

        await Database.WithInstanceAsync(database, async () =>
        {
            Assert.False(await byPassword.AttemptAsync("ada", "wrong horse"));
            Assert.True(await byPassword.AttemptAsync("ada", "correct horse"));
            Assert.False(await byId.LoginByIdAsync(42L));
            Assert.True(await byId.LoginByIdAsync(2L));
            Assert.True(await byToken.AttemptBearerTokenAsync("ada-token"));
            return 0;
        });

        Assert.Equal(1L, byPassword.UserId());
        Assert.Equal("bob", byId.User<Customer>().Login);
        Assert.False(byId.User().Data.ContainsKey("password"));
        Assert.Equal(1L, byToken.UserId());
    }

    [Fact]
    public void LoginByIdRefusesAnUnknownUser()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var authentication = AuthenticationWith(ByEmailOrLogin);

        Assert.False(Database.WithInstance(database, () => authentication.LoginById(42L)));
        Assert.False(authentication.IsLogged());
    }

    [Fact]
    public async Task RefreshReloadsTheLoggedUser()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var authentication = AuthenticationWith(ByEmailOrLogin);
        Database.WithInstance(database, () => authentication.LoginById(1L));
        Customer.UpdateRow(1L, new Dictionary<string, object?> { ["login"] = "ada-lovelace" }, database);

        Assert.Equal("ada", authentication.User<Customer>().Login);
        Assert.True(Database.WithInstance(database, () => authentication.Refresh()));
        Assert.Equal("ada-lovelace", authentication.User<Customer>().Login);
        Assert.True(await Database.WithInstanceAsync(database, () => authentication.RefreshAsync()));
    }

    [Fact]
    public void RefreshLogsOutAUserThatNoLongerExists()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var authentication = AuthenticationWith(ByEmailOrLogin);
        Database.WithInstance(database, () => authentication.LoginById(1L));
        Customer.DeleteId(1L, database);

        Assert.False(Database.WithInstance(database, () => authentication.Refresh()));
        Assert.False(authentication.IsLogged());
        Assert.False(AuthenticationWith(ByEmailOrLogin).Refresh());
    }

    [Fact]
    public void AProviderThatVerifiesNothingCannotAttempt()
    {
        var authentication = AuthenticationWith(new ModelAuthentication(typeof(Customer)));

        var exception = Assert.Throws<InvalidOperationException>(() => authentication.Attempt("ada", "correct horse"));
        Assert.Contains(nameof(IVerifiesCredentials), exception.Message);
        Assert.Throws<InvalidOperationException>(() => authentication.AttemptBearerToken("ada-token"));
    }

    [Fact]
    public void ABearerTokenAuthenticatesWithoutTouchingTheSession()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var session = new Session(new SessionConfiguration(store: new MemorySessionStore()));
        var authentication = AuthenticationWith(new TokenAuthentication(), session);

        Assert.True(Database.WithInstance(database, () => authentication.AttemptBearerToken("ada-token")));

        Assert.Equal(1L, authentication.UserId());
        Assert.False(authentication.User().Data.ContainsKey("api_token"));
        Assert.Empty(session.SaveInto(Cube.Web.Http.Response.Ok()).Cookies);
        Assert.False(Database.WithInstance(database, () => authentication.AttemptBearerToken("stolen")));
        Assert.False(authentication.IsLogged());
    }

    [Fact]
    public void ModelAuthenticationNeedsAModel() =>
        Assert.Throws<ArgumentException>(() => new ModelAuthentication(typeof(string)));

    [Fact]
    public void DispatchesTheAuthenticationEvents()
    {
        var database = Seed(DatabaseDrivers.Sqlite);
        var events = new EventDispatcher();
        var received = new List<string>();
        events.On<FailedAuthentication>(failed => received.Add($"failed {failed.Identifier}"));
        events.On<AuthenticatedUser>(authenticated => received.Add($"authenticated {authenticated.UserId}"));
        events.On<LoggedInUser>(logged => received.Add($"logged in {((Customer)logged.User).Login}"));
        events.On<LoggedOutUser>(logged => received.Add($"logged out {logged.UserId}"));
        var authentication = new Authentication(new AuthenticationConfiguration(ByEmailOrLogin), new Session(new SessionConfiguration(store: new MemorySessionStore())), events);

        Database.WithInstance(database, () =>
        {
            authentication.Attempt("ada", "wrong horse");
            authentication.Attempt("ada", "correct horse");
        });
        authentication.Logout();
        authentication.Logout();

        Assert.Equal(["failed ada", "authenticated 1", "logged in ada", "logged out 1"], received);
    }
}
