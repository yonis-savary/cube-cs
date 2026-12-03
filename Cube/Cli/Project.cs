using System.Reflection;
using System.Xml.Linq;

namespace Cube.Cli;

public sealed class Project(string directory, string rootNamespace)
{
    public string Directory { get; } = directory;

    public string RootNamespace { get; } = rootNamespace;

    // A binary run by "dotnet run" sits in <project>/bin/<configuration>/<framework>: its project is one of its ancestors
    public static Project Find(string? from = null, string? assemblyName = null)
    {
        from ??= AppContext.BaseDirectory;
        assemblyName ??= Assembly.GetEntryAssembly()?.GetName().Name
            ?? throw new InvalidOperationException("Could not find the entry assembly, give the project directory explicitly");

        for (var directory = new DirectoryInfo(from); directory is not null; directory = directory.Parent)
        {
            var projectFile = Path.Combine(directory.FullName, $"{assemblyName}.csproj");
            if (File.Exists(projectFile))
                return new Project(directory.FullName, ReadRootNamespace(projectFile) ?? assemblyName);
        }

        throw new InvalidOperationException($"Could not find [{assemblyName}.csproj] in [{from}] or above it: run this command from the sources (dotnet run), or give --directory and --namespace");
    }

    public string PathOf(string relativeDirectory) => Path.GetFullPath(Path.Combine(Directory, relativeDirectory));

    public string NamespaceOf(string directory)
    {
        var relative = Path.GetRelativePath(Directory, Path.GetFullPath(directory));
        var isOutside = relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative);
        if (isOutside)
            throw new InvalidOperationException($"[{directory}] is outside the project [{Directory}]: give its namespace with --namespace");

        var segments = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).Where(segment => segment != ".");
        return string.Join('.', segments.Prepend(RootNamespace));
    }

    static string? ReadRootNamespace(string projectFile) =>
        XDocument.Load(projectFile).Descendants("RootNamespace").Select(element => element.Value.Trim()).FirstOrDefault(value => value.Length > 0);
}
