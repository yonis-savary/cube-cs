using System.Text;
using Cube.Core;

namespace Cube.Env;

[Shared]
public sealed class Storage : Component<Storage>, IHasDefaultInstance<Storage>
{
    public Storage(string root)
    {
        Root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        OwnerOnlyFiles.CreateDirectory(Root);
    }

    public string Root { get; }

    public static Storage GetDefaultInstance() => new("Storage");

    // A path never leaves the root: ".." stops at it, and a path already under the root is read relative to it
    public string GetPath(string path = "/")
    {
        var normalized = path.Replace('\\', '/');
        var root = Root.Replace('\\', '/');
        if (normalized == root || normalized.StartsWith(root + "/", StringComparison.Ordinal))
            normalized = normalized[root.Length..];

        var segments = new List<string>();
        foreach (var segment in normalized.Split('/'))
        {
            if (segment is "" or ".")
                continue;
            if (segment == "..")
            {
                if (segments.Count > 0)
                    segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? Root : Path.Join([Root, .. segments]);
    }

    public Storage Child(string path) => new(GetPath(path));

    public Storage? Parent() => Path.GetDirectoryName(Root) is { } parent ? new Storage(parent) : null;

    public void Write(string path, string content) => Write(path, Encoding.UTF8.GetBytes(content));

    public void Write(string path, byte[] content)
    {
        var target = GetPath(path);
        OwnerOnlyFiles.CreateDirectory(Path.GetDirectoryName(target)!);
        using var file = OwnerOnlyFiles.Open(target, FileMode.Create);
        file.Write(content);
    }

    public void Append(string path, string content)
    {
        var target = GetPath(path);
        OwnerOnlyFiles.CreateDirectory(Path.GetDirectoryName(target)!);
        using var file = OwnerOnlyFiles.Open(target, FileMode.Append);
        file.Write(Encoding.UTF8.GetBytes(content));
    }

    public string Read(string path) => File.ReadAllText(GetPath(path));

    public byte[] ReadBytes(string path) => File.ReadAllBytes(GetPath(path));

    public string MakeDirectory(string path) => OwnerOnlyFiles.CreateDirectory(GetPath(path)).FullName;

    public bool Exists(string path) => IsFile(path) || IsDirectory(path);

    public bool IsFile(string path) => File.Exists(GetPath(path));

    public bool IsDirectory(string path) => Directory.Exists(GetPath(path));

    public bool Delete(string path)
    {
        var target = GetPath(path);
        if (Directory.Exists(target))
            Directory.Delete(target, true);
        else
            File.Delete(target);

        return !File.Exists(target) && !Directory.Exists(target);
    }

    public IReadOnlyList<string> Files(string path = "/") => List(path, Directory.EnumerateFiles, SearchOption.TopDirectoryOnly);

    public IReadOnlyList<string> Directories(string path = "/") => List(path, Directory.EnumerateDirectories, SearchOption.TopDirectoryOnly);

    public IReadOnlyList<string> ExploreFiles(string path = "/") => List(path, Directory.EnumerateFiles, SearchOption.AllDirectories);

    public IReadOnlyList<string> ExploreDirectories(string path = "/") => List(path, Directory.EnumerateDirectories, SearchOption.AllDirectories);

    public override string ToString() => Root;

    IReadOnlyList<string> List(string path, Func<string, string, SearchOption, IEnumerable<string>> enumerate, SearchOption depth)
    {
        var directory = GetPath(path);
        return Directory.Exists(directory) ? [.. enumerate(directory, "*", depth).Order(StringComparer.Ordinal)] : [];
    }
}
