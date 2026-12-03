using Cube.Data.Sql;
using Cube.Env;
using Cube.Env.Sessions;
using Cube.Env.Sessions.Stores;
using Cube.Security;
using Cube.Security.Providers;
using Cube.Tests.Data;

namespace Cube.Tests.Security;

public sealed class AvatarStorage(Storage storage) : UserStorage<AvatarStorage>(storage);

public sealed class UserStorageTests(TestDatabases databases) : IClassFixture<TestDatabases>
{
    readonly Storage root = new(Path.Combine(Path.GetTempPath(), $"cube-storage-{Guid.NewGuid():N}"));

    Authentication LoggedAs(long id)
    {
        var database = databases.Get(DatabaseDrivers.Sqlite);
        if (!database.HasTable(Customer.Table))
        {
            Customer.CreateTable(database);
            new Customer { Email = "ada@shop.test", Login = "ada" }.Save(database);
            new Customer { Email = "bob@shop.test", Login = "bob" }.Save(database);
        }

        var authentication = new Authentication(new AuthenticationConfiguration(new ModelAuthentication(typeof(Customer))), new Session(new SessionConfiguration(store: new MemorySessionStore())));
        Database.WithInstance(database, () => Assert.True(authentication.LoginById(id)));
        return authentication;
    }

    AvatarStorage StorageOf(Authentication authentication) =>
        Storage.WithInstance(root, () => Authentication.WithInstance(authentication, () => AvatarStorage.Instance));

    [Fact]
    public void EachUserGetsItsOwnDirectory()
    {
        var ada = StorageOf(LoggedAs(1));
        var bob = StorageOf(LoggedAs(2));

        ada.Storage.Write("avatar.png", "ada");
        bob.Storage.Write("avatar.png", "bob");

        Assert.Equal("ada", ada.Storage.Read("avatar.png"));
        Assert.Equal("bob", bob.Storage.Read("avatar.png"));
        Assert.StartsWith(root.GetPath("cube/tests/security/avatarstorage"), ada.Storage.Root);
        Assert.Equal(ada.Storage.Root, StorageOf(LoggedAs(1)).Storage.Root);
    }

    [Fact]
    public void NeedsAnAuthenticatedUser()
    {
        var anonymous = new Authentication(new AuthenticationConfiguration(new ModelAuthentication(typeof(Customer))), new Session(new SessionConfiguration(store: new MemorySessionStore())));

        var exception = Assert.Throws<InvalidOperationException>(() => StorageOf(anonymous));
        Assert.Contains("AvatarStorage", exception.Message);
    }
}
