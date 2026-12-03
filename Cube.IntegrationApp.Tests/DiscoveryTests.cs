using Cube.Data;
using Cube.Data.Sql.Migrations;
using Cube.Env.Configuration;
using Cube.IntegrationApp.Channels;
using Cube.IntegrationApp.Configuration;
using Cube.IntegrationApp.Schedules;
using Cube.Queues;
using Cube.Queues.Drivers;
using Cube.Routines;
using Cube.Security;
using Cube.Security.Providers;
using Cube.Web.Routing;
using Cube.Web.Websockets;

namespace Cube.IntegrationApp.Tests;

public sealed class DiscoveryTests : IntegrationTestCase
{
    [Fact]
    public void TheControllersDeclareTheirRoutes()
    {
        var routes = Router.Instance.Routes.SelectMany(route => route.Methods.Select(method => $"{method} {route.Path}")).ToHashSet();

        Assert.Superset(new HashSet<string>
        {
            "POST /login", "GET /me", "POST /logout",
            "GET /products", "GET /products/{product}", "POST /products", "PUT /products/{product}", "DELETE /products/{product}",
            "GET /purchases", "POST /purchases",
        }, routes);
    }

    [Fact]
    public void TheConfigurationSourceIsFound()
    {
        Assert.IsType<PasswordAuthentication>(AuthenticationConfiguration.Resolve().Provider);
        Assert.IsType<DatabaseQueueDriver>(QueueConfiguration.Resolve().Driver);
        Assert.Contains(typeof(AppConfiguration), Cube.Core.Autoloader.ClassesThatExtends<ConfigurationSource>());
    }

    [Fact]
    public void TheMigrationsAreFoundInOrder() =>
        Assert.Equal(
            ["M2026_12_01_090000_CreateCustomer", "M2026_12_01_090100_CreateProduct", "M2026_12_01_090200_CreatePurchase"],
            new MigrationManager(Database).Migrations.Select(migration => migration.Name));

    [Fact]
    public void TheScheduleDeclaresItsTasks()
    {
        var task = Assert.Single(Scheduler.Instance.Tasks);

        Assert.Equal($"{typeof(PurchaseTasks).FullName}::{nameof(PurchaseTasks.CancelStalePurchases)}", task.Name);
        Assert.True(task.Cron.Matches(new DateTime(2026, 12, 3, 14, 0, 0)));
        Assert.False(task.Cron.Matches(new DateTime(2026, 12, 3, 14, 30, 0)));
    }

    [Fact]
    public void TheChannelsAreFound() =>
        Assert.IsType<PurchaseChannel>(Assert.Single(WebsocketRouter.Instance.Channels));
}
