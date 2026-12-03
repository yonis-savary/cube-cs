namespace Cube.Cli;

public sealed record SourceDirectory(string Path, string Namespace)
{
    public static SourceDirectory FromArgs(Args args, string defaultDirectory, Func<Project>? findProject = null)
    {
        findProject ??= () => Project.Find();
        var directory = args.GetValue("d", "directory");
        var @namespace = args.GetValue("n", "namespace");

        if (directory is not null && @namespace is not null)
            return new SourceDirectory(System.IO.Path.GetFullPath(directory), @namespace);

        var project = findProject();
        var path = directory is null ? project.PathOf(defaultDirectory) : System.IO.Path.GetFullPath(directory);
        return new SourceDirectory(path, @namespace ?? project.NamespaceOf(path));
    }
}
