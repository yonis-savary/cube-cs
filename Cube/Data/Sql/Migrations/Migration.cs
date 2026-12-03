using Cube.Data.Sql.Migrations.Plans;

namespace Cube.Data.Sql.Migrations;

public abstract class Migration
{
    public virtual string Name => GetType().Name;

    public abstract void Up(Plan plan, Database database);

    public virtual void Down(Plan plan, Database database)
    {
    }

    public Exception? DryRun(Database database) => TryOnDryRunPlan(Up, database);

    public Exception? Execute(Plan plan, Database database) => Apply(Up, plan, database);

    public Exception? Revert(Plan plan, Database database) => Apply(Down, plan, database);

    static Exception? Apply(Action<Plan, Database> step, Plan plan, Database database) =>
        database.DryRun(() => TryOnDryRunPlan(step, database))
            ?? plan.SafeTransaction(transaction => step(plan, transaction)).Exception;

    static Exception? TryOnDryRunPlan(Action<Plan, Database> step, Database database)
    {
        try
        {
            step(new DryRunPlan(database), database);
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }
}
