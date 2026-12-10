using Cube.Core;

namespace Cube.Env;

public sealed class TemporaryFiles : Component<TemporaryFiles>, IDisposable
{
    readonly List<string> paths = [];
    readonly Lock pathsLock = new();

    public string Create(string prefix = "cube-")
    {
        var path = Path.Combine(Path.GetTempPath(), $"{prefix}{Guid.NewGuid():N}");
        OwnerOnlyFiles.Open(path, FileMode.CreateNew).Dispose();
        return Track(path);
    }

    internal string Track(string path)
    {
        lock (pathsLock)
            paths.Add(path);

        return path;
    }

    public void Dispose()
    {
        lock (pathsLock)
        {
            foreach (var path in paths)
                File.Delete(path);

            paths.Clear();
        }
    }
}
