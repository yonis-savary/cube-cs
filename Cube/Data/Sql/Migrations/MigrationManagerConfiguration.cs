using Cube.Env.Configuration;

namespace Cube.Data.Sql.Migrations;

public sealed class MigrationManagerConfiguration(string tableName = "__cube_migration") : ConfigurationElement<MigrationManagerConfiguration>
{
    public string TableName { get; } = tableName;
}
