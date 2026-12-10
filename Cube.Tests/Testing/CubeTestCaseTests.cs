using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;
using Cube.Env;
using Cube.Env.Caches;
using Cube.Env.Sessions;
using Cube.Queues.Drivers;
using Cube.Testing;
using Cube.Tests.Data.Sql.Migrations;
using Cube.Tests.Web.Http.Client;
using Cube.Web.Http;
using Cube.Web.Http.Client;
using Cube.Web.Routing;

namespace Cube.Tests.Testing;

public sealed class CubeTestCaseTests : CubeTestCase
{
    static readonly Router router = CreateRouter();

    protected override IEnumerable<Migration> Migrations() => [new M2026_01_01_000000_CreateSupplier()];

    protected override Router Router => router;

    static Router CreateRouter()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(
            Route.Get("/remote-title", async () =>
            {
                using var fetcher = new FaviconFetcher();
                return (await fetcher.Get("https://shop.test/title")).Response!.Text;
            }),
            Route.Get("/hello/{name}", (Request request, string name) => new { greeting = $"Hello {name}", polite = request.Query.ContainsKey("polite") }),
            Route.Post("/suppliers", (Request request) => Response.Created(Supplier.InsertRow(new Dictionary<string, object?> { ["name"] = request.GetParam("name") }))),
            Route.Get("/visits", () =>
            {
                var visits = Session.Instance.Get<long>("visits") + 1;
                Session.Instance.Set("visits", visits);
                return visits;
            }),
            Route.Get("/sample", () => Response.File(Storage.Instance.GetPath("sample.mp3"))),
            Route.Post("/uploads", (Request request) => new { name = request.GetUpload("file")?.Filename, size = request.GetUpload("file")?.Size }),
            Route.Get("/broken", object () => throw new InvalidOperationException("broken on purpose")));

        return router;
    }

    [Fact]
    public async Task AMockedFetcherAnswersInsideTheRoutesCalled()
    {
        MockHttp<FaviconFetcher>(Route.Get("/title", () => "Shop"));

        (await Get("/remote-title")).AssertOk().AssertBodyContains("Shop");
    }

    [Fact]
    public async Task AGetReachesTheRouteAndItsJson()
    {
        var response = await Get("/hello/Ada", new Dictionary<string, object?> { ["polite"] = "1" });

        response.AssertOk().AssertIsJson().AssertJson(new { greeting = "Hello Ada", polite = true });
        Assert.Equal("Hello Ada", response.Json().GetProperty("greeting").GetString());
    }

    [Fact]
    public async Task EachTestWritesInItsOwnMigratedDatabase()
    {
        Assert.Same(Database, Database.Instance);
        Assert.Empty(Supplier.Select().Fetch());

        (await PostJson("/suppliers", new { name = "Acme" })).AssertCreated().AssertJson(new { id = 1, name = "Acme" });

        AssertModelExists<Supplier>(new Dictionary<string, object?> { ["name"] = "Acme" });
        AssertModelMissing<Supplier>(new Dictionary<string, object?> { ["name"] = "Globex" });
    }

    [Fact]
    public async Task AnotherTestStartsFromAnEmptyDatabase()
    {
        Assert.Empty(Supplier.Select().Fetch());

        (await Post("/suppliers", new Dictionary<string, object?> { ["name"] = "Globex" })).AssertCreated();

        Assert.Single(Supplier.Select().Fetch());
    }

    [Fact]
    public async Task TheSessionCookieIsSentBackOnTheNextRequests()
    {
        (await Get("/visits")).AssertOk().AssertJson(1);
        (await Get("/visits")).AssertOk().AssertJson(2);

        Cookies.Clear();
        (await Get("/visits")).AssertJson(1);
    }

    [Fact]
    public async Task AnUploadReachesTheRoute()
    {
        var upload = MakeUpload("file", "some content", "notes.txt");

        var response = await Post("/uploads", uploads: [upload]);

        response.AssertOk().AssertJson(new { name = "notes.txt", size = 12 });
    }

    [Fact]
    public async Task ARangeAnswersTheSliceOfTheFile()
    {
        Storage.Write("sample.mp3", "0123456789");

        var response = await Get("/sample", headers: new Dictionary<string, string> { ["Range"] = "bytes=2-5" });

        response.AssertStatus(StatusCode.PartialContent).AssertHeader("Content-Range", "bytes 2-5/10");
        Assert.Equal("2345", response.Body);
        (await Get("/sample")).AssertOk().AssertHeader("Accept-Ranges", "bytes");
    }

    [Fact]
    public async Task AnUnhandledExceptionAnswersAnErrorInsteadOfThrowing()
    {
        (await Get("/broken")).AssertInternalServerError();
        (await Get("/missing")).AssertNotFound();
    }

    [Fact]
    public async Task AWrongStatusFailsWithTheBody()
    {
        var response = await Get("/hello/Ada");

        var failure = Assert.ThrowsAny<Exception>(() => response.AssertNotFound());

        Assert.Contains("Expected the status 404, got 200", failure.Message);
        Assert.Contains("Hello Ada", failure.Message);
    }

    [Fact]
    public void AnotherTestGetsItsOwnInMemoryDrivers()
    {
        var mine = (Database.Instance, MemoryQueueDriver.Instance, Cache.Instance, SessionConfiguration.Resolve().Store);

        using (new CubeTestCaseTests())
        {
            Assert.NotSame(mine.Item1, Database.Instance);
            Assert.NotSame(mine.Item2, MemoryQueueDriver.Instance);
            Assert.NotSame(mine.Item3, Cache.Instance);
            Assert.NotSame(mine.Item4, SessionConfiguration.Resolve().Store);
        }

        Assert.Same(mine.Item2, MemoryQueueDriver.Instance);
    }

    [Fact]
    public void TheStorageIsATemporaryDirectory()
    {
        Assert.Same(Storage, Storage.Instance);
        Assert.StartsWith(Path.GetTempPath(), Storage.Root);
    }
}
