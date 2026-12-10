using Cube.Env;
using Cube.Web.Http;

namespace Cube.Web.Helpers.LargeUploads;

public sealed class LargeUpload
{
    const string ChunkPrefix = "chunk-";

    readonly Storage transfers;
    readonly Storage chunks;
    readonly LargeUploadManagerConfiguration configuration;

    internal LargeUpload(string token, Storage transfers, LargeUploadManagerConfiguration configuration)
    {
        Token = token;
        this.transfers = transfers;
        this.configuration = configuration;
        chunks = transfers.Child(token);
    }

    public string Token { get; }

    public long Size => ChunkFiles().Sum(file => file.Length);

    public async Task<LargeUploadStatus> AddChunkAsync(int index, ReadOnlyMemory<byte> content, CancellationToken cancellation = default)
    {
        if (index < 0 || index >= configuration.MaxChunks)
            return LargeUploadStatus.InvalidChunk;

        var name = ChunkPrefix + index;
        var others = ChunkFiles().Where(file => file.Name != name).Sum(file => file.Length);
        if (others + content.Length > configuration.MaxSize)
            return LargeUploadStatus.TooLarge;

        // Written aside then renamed, so a chunk sent twice at once or cut by a crash never leaves a partial file
        var part = chunks.GetPath($"{name}.{Guid.NewGuid():N}.part");
        await using (var file = OwnerOnlyFiles.Open(part, FileMode.CreateNew, FileOptions.Asynchronous))
            await file.WriteAsync(content, cancellation);

        File.Move(part, chunks.GetPath(name), overwrite: true);
        Directory.SetLastWriteTimeUtc(chunks.Root, DateTime.UtcNow);
        return LargeUploadStatus.Ok;
    }

    public async Task<LargeUploadResult> FinishAsync(int chunkCount, string filename, TemporaryFiles? temporaryFiles = null, CancellationToken cancellation = default)
    {
        if (chunkCount < 1 || chunkCount > configuration.MaxChunks)
            return new LargeUploadResult(LargeUploadStatus.InvalidChunk);

        var parts = Enumerable.Range(0, chunkCount).Select(index => new FileInfo(chunks.GetPath(ChunkPrefix + index))).ToList();
        if (!parts.All(part => part.Exists))
            return new LargeUploadResult(LargeUploadStatus.MissingChunks);

        var size = parts.Sum(part => part.Length);
        if (size > configuration.MaxSize)
            return new LargeUploadResult(LargeUploadStatus.TooLarge);

        // A unique name, so a finish sent twice at once never deletes the file the other one assembled
        var target = transfers.GetPath($"{Token}.{Guid.NewGuid():N}.upload");
        try
        {
            await Assemble(parts, target, cancellation);
        }
        catch (Exception)
        {
            File.Delete(target);
            throw;
        }

        Delete();
        (temporaryFiles ?? TemporaryFiles.Instance).Track(target);
        var name = Path.GetFileName(filename);
        return new LargeUploadResult(LargeUploadStatus.Ok, new Upload("file", name, TypeOf(target, name), target, size));
    }

    public void Delete() => transfers.Delete(Token);

    static async Task Assemble(IEnumerable<FileInfo> parts, string target, CancellationToken cancellation)
    {
        await using var output = OwnerOnlyFiles.Open(target, FileMode.CreateNew, FileOptions.Asynchronous);
        foreach (var part in parts)
        {
            await using var input = new FileStream(part.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await input.CopyToAsync(output, cancellation);
        }
    }

    // A signature in the content wins over the name the client sent; text or unknown content is typed by its extension
    static string TypeOf(string path, string filename)
    {
        var detected = MimeTypes.FromFile(path);
        if (detected is not (MimeTypes.Default or "text/plain"))
            return detected;

        var named = MimeTypes.FromFileName(filename);
        return named == MimeTypes.Default ? detected : named;
    }

    IEnumerable<FileInfo> ChunkFiles() =>
        chunks.Files()
            .Select(path => new FileInfo(path))
            .Where(file => file.Name.StartsWith(ChunkPrefix, StringComparison.Ordinal) && file.Extension == "");
}
