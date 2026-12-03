using Cube.Cli;

namespace Cube.Tests.Cli;

public sealed class ProjectTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), $"cube-{Guid.NewGuid():N}");

    public ProjectTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "Shop", "bin", "Debug", "net10.0"));
        File.WriteAllText(Path.Combine(root, "Shop", "Shop.csproj"), "<Project><PropertyGroup><RootNamespace>Acme.Shop</RootNamespace></PropertyGroup></Project>");
    }

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void FindsTheProjectAboveTheBinary()
    {
        var project = Project.Find(Path.Combine(root, "Shop", "bin", "Debug", "net10.0"), "Shop");

        Assert.Equal(Path.Combine(root, "Shop"), project.Directory);
        Assert.Equal("Acme.Shop", project.RootNamespace);
        Assert.Equal("Acme.Shop.Models", project.NamespaceOf(project.PathOf("Models")));
        Assert.Equal("Acme.Shop.Billing.Migrations", project.NamespaceOf(project.PathOf("Billing/Migrations")));
        Assert.Throws<InvalidOperationException>(() => project.NamespaceOf(root));
    }

    [Fact]
    public void FindsTheProjectOfTheRunningBinary()
    {
        Assert.Equal("Cube.Tests", Project.Find().RootNamespace);
    }

    [Fact]
    public void UsesTheAssemblyNameWithoutRootNamespace()
    {
        File.WriteAllText(Path.Combine(root, "Shop", "Shop.csproj"), "<Project />");

        Assert.Equal("Shop", Project.Find(Path.Combine(root, "Shop"), "Shop").RootNamespace);
    }

    [Fact]
    public void FailsOutsideOfAProject()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Project.Find(root, "Shop"));
        Assert.Contains("Shop.csproj", exception.Message);
    }

    [Fact]
    public void ResolvesASourceDirectoryFromTheArguments()
    {
        var project = Project.Find(Path.Combine(root, "Shop"), "Shop");
        var models = Path.Combine(root, "Shop", "Catalog", "Models");

        Assert.Equal(new SourceDirectory(project.PathOf("Models"), "Acme.Shop.Models"), SourceDirectory.FromArgs(new Args(), "Models", () => project));
        Assert.Equal(new SourceDirectory(models, "Acme.Shop.Catalog.Models"), SourceDirectory.FromArgs(Args.FromArgv(["-d", models]), "Models", () => project));
        Assert.Equal(new SourceDirectory(models, "Catalog"), SourceDirectory.FromArgs(Args.FromArgv(["-d", models, "--namespace", "Catalog"]), "Models", () => throw new InvalidOperationException("not needed")));
    }
}
