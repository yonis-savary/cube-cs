namespace Cube.Data.Sql.Migrations;

public sealed class FailedMigrationException(string migration, Exception cause)
    : Exception($"Migration [{migration}] failed: {cause.Message}", cause)
{
    public string Migration { get; } = migration;
}
