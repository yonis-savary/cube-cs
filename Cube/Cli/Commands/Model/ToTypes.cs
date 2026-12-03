using Cube.Data.Models.Generation;

namespace Cube.Cli.Commands.Model;

public sealed class ToTypes(ToTypesConfiguration configuration) : Command
{
    public override string Scope => "models";

    public override string Description => "Write TypeScript types for your models (storage/cube-types.ts unless ToTypesConfiguration says otherwise)";

    public override int Execute(Args args)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configuration.OutputFile)!);
        File.WriteAllText(configuration.OutputFile, TypeScriptTypes.OfDiscoveredModels());
        Terminal.Print($"Written file {configuration.OutputFile}");
        return 0;
    }
}
