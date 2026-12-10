using Cube.Env.Configuration;
using Cube.Web.Http;

namespace Cube.Web.Helpers.LargeUploads;

public sealed class LargeUploadManagerConfiguration(
    string storageName = "LargeUploads",
    long maxSize = Upload.GB,
    int maxChunks = 10_000,
    TimeSpan? lifetime = null) : ConfigurationElement<LargeUploadManagerConfiguration>
{
    public string StorageName { get; } = storageName;

    public long MaxSize { get; } = maxSize > 0
        ? maxSize
        : throw new ArgumentOutOfRangeException(nameof(maxSize), maxSize, "The maximum size of a large upload must be a positive number of bytes");

    public int MaxChunks { get; } = maxChunks > 0
        ? maxChunks
        : throw new ArgumentOutOfRangeException(nameof(maxChunks), maxChunks, "The maximum number of chunks of a large upload must be positive");

    public TimeSpan Lifetime { get; } = lifetime is null || lifetime > TimeSpan.Zero
        ? lifetime ?? TimeSpan.FromDays(1)
        : throw new ArgumentOutOfRangeException(nameof(lifetime), lifetime, "The lifetime of a large upload must be positive");
}
