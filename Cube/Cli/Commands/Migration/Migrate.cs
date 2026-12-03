using Cube.Core;
using Cube.Data.Sql.Migrations;
using Cube.Helpers;
using ModelsGenerate = Cube.Cli.Commands.Model.Generate;

namespace Cube.Cli.Commands.Migration;

public sealed class Migrate : Command
{
    public override string Scope => "migrate";

    public override string Description => "Execute the pending migrations in your database, then regenerate the models out of production";

    public override string Manual => """
        migrate:migrate [--skip-generation]

        Execute the pending migrations in name order, each one dry-run first, then run models:generate unless in production

        -s, --skip-generation  Do not regenerate the models
        """;

    public override int Execute(Args args)
    {
        try
        {
            Injector.Instance.Instanciate<MigrationManager>().ExecuteAllMigrations();
        }
        catch (FailedMigrationException failure)
        {
            return Abort(failure.Message);
        }

        return GenerateModels(args);
    }

    // Models are generated and committed at development time: production code is never rewritten from the live schema
    internal static int GenerateModels(Args args) =>
        EnvironmentHelpers.IsProduction() || args.Has("s", "skip-generation")
            ? 0
            : Call<ModelsGenerate>(args);
}
