using Cube.Data.Models.Generation;
using Cube.Data.Sql;

namespace Cube.Cli.Commands.Model;

public sealed class Generate : Command
{
    public override string Scope => "models";

    public override string Description => "Generate one model file per table of your database";

    public override string Manual => """
        models:generate [--directory <path>] [--namespace <namespace>]

        Write one partial model, <Class>.g.cs, per table of your database, in the Models directory of your project.
        The .g.cs files are rewritten entirely: keep your own code in <Class>.cs

        -d, --directory  The directory to write them in, relative to the working directory
        -n, --namespace  Their namespace, derived from the directory inside the project by default
        """;

    public override int Execute(Args args)
    {
        var target = SourceDirectory.FromArgs(args, "Models");

        foreach (var file in ModelGenerator.GenerateInto(target.Path, target.Namespace, Database.Instance))
            Terminal.Print($"Generated {file}");

        return 0;
    }
}
