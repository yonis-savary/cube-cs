using System.Text;
using Cube.Data.Sql.Migrations;
using Cube.Env;
using Cube.Testing;
using Cube.Web.Helpers.LargeUploads;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.Routing;

namespace Cube.Tests.Web.Helpers.LargeUploads;

public sealed class LargeUploadRoutesTests : CubeTestCase
{
    static readonly Router router = CreateRouter();

    protected override IEnumerable<Migration> Migrations() => [];

    protected override Router Router => router;

    sealed class FinishTrackUploadRequest : Request
    {
        public override Rule GetRules() => Param.Object(new()
        {
            ["chunks"] = Param.Integer().IsBetween(1L, 10_000L),
            ["filename"] = Param.String(),
        });
    }

    static Router CreateRouter()
    {
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(
            Route.Post("/track-uploads", Start),
            Route.Put("/track-uploads/{token}/{int:chunk}", AddChunk),
            Route.Post("/track-uploads/{token}/finish", Finish));

        return router;
    }

    static object Start(Request request, LargeUploadManager uploads) => new { token = uploads.Start().Token };

    static async Task<Response> AddChunk(Request request, string token, int chunk, LargeUploadManager uploads)
    {
        if (uploads.Find(token) is not { } upload)
            return Response.NotFound("Unknown upload");

        return await upload.AddChunkAsync(chunk, request.RawBody) switch
        {
            LargeUploadStatus.Ok => Response.NoContent(),
            LargeUploadStatus.TooLarge => Response.ContentTooLarge("The track is too large"),
            _ => Response.UnprocessableContent("Invalid chunk"),
        };
    }

    static async Task<Response> Finish(FinishTrackUploadRequest request, string token, LargeUploadManager uploads)
    {
        if (uploads.Find(token) is not { } upload)
            return Response.NotFound("Unknown upload");

        var result = await upload.FinishAsync((int)request.Validated<long>("chunks"), request.Validated<string>("filename")!);
        if (result.Upload is not { } track)
            return Response.UnprocessableContent(result.Status.ToString());

        return Response.Created(new { path = Path.GetRelativePath(Storage.Instance.Root, track.Move("Tracks", track.Filename)!) });
    }

    Task<ResponseAssert> PutChunk(string token, int chunk, string content) =>
        Send(new Request("PUT", $"/track-uploads/{token}/{chunk}", headers: new Dictionary<string, string> { ["Content-Type"] = "application/octet-stream" }, rawBody: Encoding.UTF8.GetBytes(content)));

    [Fact]
    public async Task ATrackSentInChunksIsAssembledAndMoved()
    {
        var token = (await Post("/track-uploads")).AssertOk().Json().GetProperty("token").GetString()!;

        (await PutChunk(token, 1, "world")).AssertNoContent();
        (await PutChunk(token, 0, "hello ")).AssertNoContent();
        var finished = await PostJson($"/track-uploads/{token}/finish", new { chunks = 2, filename = "greeting.mp3" });

        finished.AssertCreated().AssertJson(new { path = Path.Combine("Tracks", "greeting.mp3") });
        Assert.Equal("hello world", Storage.Read("Tracks/greeting.mp3"));
        (await PutChunk(token, 2, "again")).AssertNotFound();
    }

    [Fact]
    public async Task AMissingChunkIsReportedAtTheEnd()
    {
        var token = (await Post("/track-uploads")).Json().GetProperty("token").GetString()!;
        await PutChunk(token, 0, "hello ");

        (await PostJson($"/track-uploads/{token}/finish", new { chunks = 2, filename = "greeting.mp3" }))
            .AssertUnprocessableContent()
            .AssertBodyContains("MissingChunks");
    }

    [Fact]
    public async Task AnInventedTokenIsUnknown() =>
        (await PutChunk("0123456789abcdef0123456789abcdef", 0, "hello")).AssertNotFound();
}
