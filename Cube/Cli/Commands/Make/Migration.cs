using Cube.Data.Sql.Migrations;
using Cube.Data.Sql.Queries;

namespace Cube.Cli.Commands.Make;

public sealed class Migration : Command
{
    public override string Scope => "make";

    public override string Description => "Given a class name, create a database migration file (make:migration CreateCourier)";

    public override string Manual => """
        make:migration <Name> [--directory <path>] [--namespace <namespace>]

        Write an empty migration named M<yyyy_MM_dd_HHmmss>_<Name> in the Migrations directory of your project

        -d, --directory  The directory to write it in, relative to the working directory
        -n, --namespace  Its namespace, derived from the directory inside the project by default
        """;

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } name)
            return Abort("A migration name is needed, e.g. make:migration CreateCourier");
        if (!Identifier.IsColumn(name))
            return Abort($"[{name}] cannot be part of a class name, expected letters, digits and underscores");

        var target = SourceDirectory.FromArgs(args, "Migrations");
        Terminal.Print($"Written file {MigrationManager.CreateMigration(name, target.Path, target.Namespace)}");
        return 0;
    }
}
