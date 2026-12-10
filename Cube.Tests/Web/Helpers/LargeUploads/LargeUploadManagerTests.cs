using System.Text;
using Cube.Env;
using Cube.Web.Helpers.LargeUploads;
using Cube.Web.Http;

namespace Cube.Tests.Web.Helpers.LargeUploads;

public sealed class LargeUploadManagerTests : IDisposable
{
    readonly Storage storage = new(Path.Combine(Path.GetTempPath(), $"cube-large-uploads-{Guid.NewGuid():N}"));
    readonly TemporaryFiles temporaryFiles = new();

    public void Dispose()
    {
        temporaryFiles.Dispose();
        Directory.Delete(storage.Root, true);
    }

    LargeUploadManager Manager(long maxSize = 100, int maxChunks = 10, TimeSpan? lifetime = null) =>
        new(new LargeUploadManagerConfiguration("Transfers", maxSize, maxChunks, lifetime), storage);

    static ReadOnlyMemory<byte> Bytes(string content) => Encoding.UTF8.GetBytes(content);

    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void AStartedUploadHasAnUnguessableTokenAndAPrivateDirectory()
    {
        var manager = Manager();

        var first = manager.Start();
        var second = manager.Start();

        Assert.Matches("^[0-9a-f]{32}$", first.Token);
        Assert.NotEqual(first.Token, second.Token);
        Assert.True(storage.IsDirectory($"Transfers/{first.Token}"));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(storage.GetPath($"Transfers/{first.Token}")));
    }

    [Fact]
    public async Task ChunksAreAssembledInTheOrderOfTheirIndex()
    {
        var manager = Manager();
        var upload = manager.Start();

        Assert.Equal(LargeUploadStatus.Ok, await upload.AddChunkAsync(2, Bytes("cd"), Cancellation));
        Assert.Equal(LargeUploadStatus.Ok, await upload.AddChunkAsync(0, Bytes("ID3"), Cancellation));
        Assert.Equal(LargeUploadStatus.Ok, await upload.AddChunkAsync(1, Bytes("ab"), Cancellation));
        var result = await manager.Find(upload.Token)!.FinishAsync(3, "../album/track.mp3", temporaryFiles, Cancellation);

        var file = Assert.IsType<Upload>(result.Upload);
        Assert.Equal((LargeUploadStatus.Ok, "track.mp3", "mp3", "audio/mpeg", 7L), (result.Status, file.Filename, file.Extension, file.Type, file.Size));
        Assert.Equal("ID3abcd", Encoding.UTF8.GetString(file.ReadAllBytes()));
        Assert.Null(manager.Find(upload.Token));
        Assert.Empty(storage.Directories("Transfers"));
    }

    [Fact]
    public async Task TheAssembledFileMovesLikeAnUpload()
    {
        var upload = Manager().Start();
        await upload.AddChunkAsync(0, Bytes("ID3 tags"), Cancellation);
        var file = (await upload.FinishAsync(1, "track.mp3", temporaryFiles, Cancellation)).Upload!;

        var path = file.Move(storage.Child("Tracks"), "track.mp3");

        Assert.Equal(storage.GetPath("Tracks/track.mp3"), path);
        Assert.Equal("ID3 tags", storage.Read("Tracks/track.mp3"));
        temporaryFiles.Dispose();
        Assert.True(storage.IsFile("Tracks/track.mp3"));
    }

    [Fact]
    public async Task AnAssembledFileNotMovedIsDeletedWithTheRequest()
    {
        var upload = Manager().Start();
        await upload.AddChunkAsync(0, Bytes("ID3"), Cancellation);
        var file = (await upload.FinishAsync(1, "track.mp3", temporaryFiles, Cancellation)).Upload!;

        temporaryFiles.Dispose();

        Assert.False(File.Exists(file.TempName));
    }

    [Theory]
    [InlineData("ID3", "notes.txt", "audio/mpeg")]
    [InlineData("artist,title", "playlist.csv", "text/csv")]
    [InlineData("RIFF\u0000\u0001", "track.wav", "audio/wav")]
    [InlineData("artist,title", "playlist", "text/plain")]
    [InlineData("\u0000\u0001", "track.unknown", "application/octet-stream")]
    public async Task TheAssembledFileIsTypedByItsContentThenItsExtension(string content, string filename, string type)
    {
        var upload = Manager().Start();
        await upload.AddChunkAsync(0, Bytes(content), Cancellation);

        var file = (await upload.FinishAsync(1, filename, temporaryFiles, Cancellation)).Upload!;

        Assert.Equal(type, file.Type);
    }

    [Fact]
    public async Task AFinishSentTwiceAtOnceKeepsTheFileItAssembled()
    {
        const int chunkCount = 16;
        var chunk = new byte[256 * (int)Upload.KB];
        var upload = Manager(maxSize: chunkCount * chunk.Length, maxChunks: chunkCount).Start();
        for (var index = 0; index < chunkCount; index++)
            await upload.AddChunkAsync(index, chunk, Cancellation);

        var finishes = Enumerable.Range(0, 2).Select(_ => Task.Run(() => upload.FinishAsync(chunkCount, "track.mp3", temporaryFiles, Cancellation), Cancellation)).ToList();
        await Task.WhenAll(finishes).ContinueWith(_ => { }, Cancellation);

        var assembled = finishes.Where(finish => finish.IsCompletedSuccessfully).Select(finish => finish.Result.Upload!).ToList();
        Assert.NotEmpty(assembled);
        Assert.All(assembled, file => Assert.Equal(chunkCount * chunk.Length, new FileInfo(file.TempName).Length));
    }

    [Fact]
    public async Task AChunkSentAgainReplacesTheFirstOne()
    {
        var upload = Manager(maxSize: 4).Start();

        await upload.AddChunkAsync(0, Bytes("xxxx"), Cancellation);
        Assert.Equal(LargeUploadStatus.Ok, await upload.AddChunkAsync(0, Bytes("abcd"), Cancellation));

        Assert.Equal(4, upload.Size);
        Assert.Equal("abcd", Encoding.UTF8.GetString((await upload.FinishAsync(1, "notes.txt", temporaryFiles, Cancellation)).Upload!.ReadAllBytes()));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public async Task AChunkIndexOutsideTheLimitsIsRefused(int index)
    {
        var upload = Manager().Start();

        Assert.Equal(LargeUploadStatus.InvalidChunk, await upload.AddChunkAsync(index, Bytes("a"), Cancellation));
        Assert.Equal(0, upload.Size);
    }

    [Fact]
    public async Task AChunkTakingTheUploadOverTheMaximumSizeIsNotWritten()
    {
        var upload = Manager(maxSize: 5).Start();
        await upload.AddChunkAsync(0, Bytes("abc"), Cancellation);

        Assert.Equal(LargeUploadStatus.TooLarge, await upload.AddChunkAsync(1, Bytes("def"), Cancellation));
        Assert.Equal(3, upload.Size);
    }

    [Theory]
    [InlineData(0, LargeUploadStatus.InvalidChunk)]
    [InlineData(11, LargeUploadStatus.InvalidChunk)]
    [InlineData(3, LargeUploadStatus.MissingChunks)]
    public async Task FinishingRequiresEveryChunkUpToTheCount(int chunkCount, LargeUploadStatus expected)
    {
        var upload = Manager().Start();
        await upload.AddChunkAsync(0, Bytes("a"), Cancellation);
        await upload.AddChunkAsync(2, Bytes("c"), Cancellation);

        var result = await upload.FinishAsync(chunkCount, "notes.txt", temporaryFiles, Cancellation);

        Assert.Equal((expected, null), (result.Status, result.Upload));
        Assert.Equal(2, upload.Size);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../Transfers")]
    [InlineData("0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]
    public void AnUnknownOrMalformedTokenFindsNothing(string token) =>
        Assert.Null(Manager().Find(token));

    [Fact]
    public async Task AnUploadLeftAloneLongerThanItsLifetimeExpires()
    {
        var manager = Manager(lifetime: TimeSpan.FromHours(1));
        var abandoned = manager.Start();
        var active = manager.Start();
        await active.AddChunkAsync(0, Bytes("a"), Cancellation);
        Directory.SetLastWriteTimeUtc(storage.GetPath($"Transfers/{abandoned.Token}"), DateTime.UtcNow.AddHours(-2));

        Assert.Null(manager.Find(abandoned.Token));
        Assert.Equal(1, manager.DeleteExpired());
        Assert.False(storage.Exists($"Transfers/{abandoned.Token}"));
        Assert.NotNull(manager.Find(active.Token));
    }

    [Fact]
    public void StartingAnUploadDeletesTheExpiredOnes()
    {
        var manager = Manager(lifetime: TimeSpan.FromHours(1));
        var abandoned = manager.Start();
        Directory.SetLastWriteTimeUtc(storage.GetPath($"Transfers/{abandoned.Token}"), DateTime.UtcNow.AddDays(-1));

        manager.Start();

        Assert.False(storage.Exists($"Transfers/{abandoned.Token}"));
    }

    [Fact]
    public void AnInvalidConfigurationThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LargeUploadManagerConfiguration(maxSize: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LargeUploadManagerConfiguration(maxChunks: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LargeUploadManagerConfiguration(lifetime: TimeSpan.Zero));
    }
}
