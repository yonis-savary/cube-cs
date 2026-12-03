using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cube.Env.Caches.Drivers;

public sealed class LocalDiskCacheDriver(Storage? storage = null) : ICacheDriver
{
    const string Extension = ".cache";
    const string IncrementLockFile = ".increment-lock";

    readonly Lock incrementLock = new();

    public Storage Storage { get; } = storage ?? Storage.Instance.Child("Cache");

    public string? Get(string key) => Find(key)?.Payload;

    public void Set(string key, string payload, TimeSpan timeToLive) => Write(CachedEntry.From(key, payload, timeToLive));

    public void Delete(string key) => File.Delete(FileOf(key));

    public long Increment(string key, long by, TimeSpan timeToLive)
    {
        lock (incrementLock)
        {
            // Another process may increment the same counter: the lock file serializes them all
            using var processLock = AcquireIncrementLock();
            var entry = (Find(key) ?? CachedEntry.From(key, "0", timeToLive)).Incremented(by);
            Write(entry);
            return long.Parse(entry.Payload, CultureInfo.InvariantCulture);
        }
    }

    public IReadOnlyList<string> Clear(string keyPrefix)
    {
        var removed = new List<string>();
        foreach (var file in Storage.Files().Where(file => file.EndsWith(Extension, StringComparison.Ordinal)))
        {
            if (Read(file) is not { } entry || !entry.Key.StartsWith(keyPrefix, StringComparison.Ordinal))
                continue;

            File.Delete(file);
            removed.Add(entry.Key);
        }

        return removed;
    }

    CachedEntry? Find(string key)
    {
        var file = FileOf(key);
        if (Read(file) is not { } entry)
            return null;
        if (entry.IsAlive())
            return entry;

        File.Delete(file);
        return null;
    }

    static CachedEntry? Read(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<CachedEntry>(File.ReadAllText(file));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    // Written aside then moved, so a reader never sees a half-written entry
    void Write(CachedEntry entry)
    {
        var file = FileOf(entry.Key);
        var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(entry));
        File.Move(temporary, file, overwrite: true);
    }

    // Hashed, so any key makes a valid file name of a bounded length
    string FileOf(string key) =>
        Storage.GetPath(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + Extension);

    FileStream AcquireIncrementLock()
    {
        var path = Storage.GetPath(IncrementLockFile);
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(5);
            }
        }
    }
}
