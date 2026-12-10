using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Cube.Core;
using Cube.Env;

namespace Cube.Web.Helpers.LargeUploads;

public sealed partial class LargeUploadManager(LargeUploadManagerConfiguration? configuration = null, Storage? storage = null) : Component<LargeUploadManager>
{
    const int TokenLength = 32;

    public LargeUploadManagerConfiguration Configuration { get; } = configuration ?? LargeUploadManagerConfiguration.Resolve();

    Storage Transfers => (storage ?? Storage.Instance).Child(Configuration.StorageName);

    public LargeUpload Start()
    {
        var transfers = Transfers;
        DeleteExpired(transfers);

        var token = RandomNumberGenerator.GetHexString(TokenLength, lowercase: true);
        transfers.MakeDirectory(token);
        return new LargeUpload(token, transfers, Configuration);
    }

    public LargeUpload? Find(string token)
    {
        var transfers = Transfers;
        if (!TokenFormat().IsMatch(token) || !transfers.IsDirectory(token) || IsExpired(transfers.GetPath(token)))
            return null;

        return new LargeUpload(token, transfers, Configuration);
    }

    public int DeleteExpired() => DeleteExpired(Transfers);

    int DeleteExpired(Storage transfers)
    {
        var expired = transfers.Directories().Concat(transfers.Files()).Where(IsExpired).ToList();
        foreach (var path in expired)
            transfers.Delete(path);

        return expired.Count;
    }

    bool IsExpired(string path) => Directory.GetLastWriteTimeUtc(path) + Configuration.Lifetime < DateTime.UtcNow;

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex TokenFormat();
}
