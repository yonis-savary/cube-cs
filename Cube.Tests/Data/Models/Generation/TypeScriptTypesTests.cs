using Cube.Cli;
using Cube.Cli.Commands.Model;
using Cube.Data.Models.Generation;

namespace Cube.Tests.Data.Models.Generation;

public sealed class TypeScriptTypesTests
{
    [Fact]
    public void WritesTheFieldsAndRelationsOfAModel()
    {
        Assert.Equal("""
            export type Product = {
                id: number
                name: string
                price?: string
                in_stock: boolean
                release_date?: string
                created_at?: string
                metadata?: unknown
                agency_id?: number
                agency?: Agency
            }
            export type Products = Array<Product>
            """, TypeScriptTypes.Of(typeof(Product)));
    }

    [Fact]
    public void AHasManyIsAnOptionalArray()
    {
        var types = TypeScriptTypes.Of([typeof(Agency), typeof(Product)]);

        Assert.Contains("    products?: Array<Product>\n", types);
        Assert.Contains("export type Agencies = Array<Agency>\n\nexport type Product = {", types);
    }

    [Fact]
    public void ModelsToTypesWritesTheConfiguredFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"cube-types-{Guid.NewGuid():N}", "cube-types.ts");
        try
        {
            Assert.Equal(0, new ToTypes(new ToTypesConfiguration(file)).Execute(new Args()));
            Assert.Contains("export type Agency = {", File.ReadAllText(file));
            Assert.Equal("models:to-types", new ToTypes(new ToTypesConfiguration(file)).FullIdentifier);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
    }
}
