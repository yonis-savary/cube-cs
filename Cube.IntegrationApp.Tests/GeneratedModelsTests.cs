using Cube.Data.Models.Generation;

namespace Cube.IntegrationApp.Tests;

public sealed class GeneratedModelsTests : IntegrationTestCase
{
    // The committed models are those models:generate writes from the migrations: a change to either must come with the other
    [Fact]
    public void TheModelsMatchTheMigratedSchema()
    {
        var directory = Path.Combine(FindRepository(), "Cube.IntegrationApp", "Models");

        foreach (var model in ModelGenerator.Generate("Cube.IntegrationApp.Models", Database))
            Assert.Equal(model.Content, File.ReadAllText(Path.Combine(directory, model.FileName)));
    }

    static string FindRepository()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Cube.slnx")))
                return directory.FullName;
        }

        throw new InvalidOperationException($"No Cube.slnx above {AppContext.BaseDirectory}");
    }
}
