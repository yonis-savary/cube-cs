using System.Globalization;
using Cube.Core;
using Cube.Data.Sql.Migrations;

namespace Cube.Cli.Commands.Migration;

public sealed class Rollback : Command
{
    public override string Scope => "migrate";

    public override string Description => "Revert the last applied migrations, one by default (migrate:rollback --steps=3)";

    public override int Execute(Args args)
    {
        var steps = args.GetValue(null, "steps", "1")!;
        var isPositive = int.TryParse(steps, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0;
        if (!isPositive)
            return Abort($"--steps expects a positive integer, got [{steps}]");

        try
        {
            Injector.Instance.Instanciate<MigrationManager>().Rollback(count);
        }
        catch (FailedMigrationException failure)
        {
            return Abort(failure.Message);
        }

        return Migrate.GenerateModels(args);
    }
}
