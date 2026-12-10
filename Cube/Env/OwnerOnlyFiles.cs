namespace Cube.Env;

internal static class OwnerOnlyFiles
{
    const UnixFileMode FilePermissions = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    const UnixFileMode DirectoryPermissions = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static FileStream Open(string path, FileMode mode, FileOptions fileOptions = FileOptions.None)
    {
        var options = new FileStreamOptions { Mode = mode, Access = FileAccess.Write, Options = fileOptions };
        // Setting UnixCreateMode throws on Windows, even to null
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = FilePermissions;

        return new FileStream(path, options);
    }

    public static DirectoryInfo CreateDirectory(string path) =>
        OperatingSystem.IsWindows() ? Directory.CreateDirectory(path) : Directory.CreateDirectory(path, DirectoryPermissions);
}
