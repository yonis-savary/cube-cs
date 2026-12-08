using System.Runtime.Versioning;
using Cube.Env;

namespace Cube.Tests.Env;

public sealed class StorageTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("cube-storage-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData("invoices/2026.csv", "invoices/2026.csv")]
    [InlineData("/invoices/../reports/./week.csv", "reports/week.csv")]
    [InlineData("../../etc/passwd", "etc/passwd")]
    [InlineData("/", "")]
    public void APathNeverLeavesTheRoot(string path, string expected)
    {
        var storage = new Storage(root);

        Assert.Equal(expected == "" ? root : Path.Combine(root, expected), storage.GetPath(path));
    }

    [Fact]
    public void APathAlreadyUnderTheRootIsKept()
    {
        var storage = new Storage(root);

        Assert.Equal(Path.Combine(root, "logs", "app.log"), storage.GetPath(Path.Combine(root, "logs", "app.log")));
    }

    [Fact]
    public void WritesReadsAndListsFiles()
    {
        var storage = new Storage(root);

        storage.Write("reports/week.csv", "id,total");
        storage.Append("reports/week.csv", "\n1,42");
        storage.Write("reports/2026/january.csv", [0x41]);

        Assert.Equal("id,total\n1,42", storage.Read("reports/week.csv"));
        Assert.Equal([0x41], storage.ReadBytes("reports/2026/january.csv"));
        Assert.Equal([storage.GetPath("reports/week.csv")], storage.Files("reports"));
        Assert.Equal([storage.GetPath("reports/2026")], storage.Directories("reports"));
        Assert.Equal(2, storage.ExploreFiles().Count);
        Assert.True(storage.IsDirectory("reports") && storage.IsFile("reports/week.csv") && storage.Exists("reports"));
        Assert.Empty(storage.Files("missing"));

        Assert.True(storage.Delete("reports"));
        Assert.False(storage.Exists("reports"));
    }

    [Fact]
    public void AChildIsConfinedToo()
    {
        var reports = new Storage(root).Child("reports");

        Assert.Equal(Path.Combine(root, "reports"), reports.Root);
        Assert.True(Directory.Exists(reports.Root));
        Assert.Equal(Path.Combine(root, "reports", "passwd"), reports.GetPath("../passwd"));
        Assert.Equal(root, reports.Parent()!.Root);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void CreatedFilesAndDirectoriesAreReadableByTheirOwnerOnly()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions only");
        var storage = new Storage(Path.Combine(root, "private"));

        storage.Write("invoices/2026.csv", "id,total");
        storage.Append("logs/app.log", "started");
        storage.MakeDirectory("exports");

        const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        const UnixFileMode OwnerOnlyDirectory = OwnerOnlyFile | UnixFileMode.UserExecute;
        Assert.Equal(OwnerOnlyDirectory, File.GetUnixFileMode(storage.Root));
        Assert.Equal(OwnerOnlyDirectory, File.GetUnixFileMode(storage.GetPath("invoices")));
        Assert.Equal(OwnerOnlyDirectory, File.GetUnixFileMode(storage.GetPath("exports")));
        Assert.Equal(OwnerOnlyFile, File.GetUnixFileMode(storage.GetPath("invoices/2026.csv")));
        Assert.Equal(OwnerOnlyFile, File.GetUnixFileMode(storage.GetPath("logs/app.log")));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void ATemporaryFileIsReadableByItsOwnerOnly()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions only");
        using var temporaryFiles = new TemporaryFiles();

        var path = temporaryFiles.Create("cube-upload-");

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }
}
