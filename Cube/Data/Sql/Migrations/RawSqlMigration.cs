namespace Cube.Data.Sql.Migrations;

public abstract class RawSqlMigration : Migration
{
    protected abstract string UpScript { get; }

    protected virtual string DownScript => "";

    public override void Up(Plan plan, Database database) => database.Exec(UpScript);

    public override void Down(Plan plan, Database database)
    {
        if (DownScript.Length > 0)
            database.Exec(DownScript);
    }
}
