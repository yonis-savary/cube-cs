using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace Cube.Data.Sql.Builders;

public sealed class SqliteBuilder : QueryBuilder
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.Sqlite;

    public override IReadOnlyList<char> IdentifierDelimiters => ['`', '"'];

    public override string UnboundedLimit => "-1";

    protected override string RowIdentifier => "rowid";

    protected override string LastInsertIdQuery => "SELECT last_insert_rowid()";

    public override DbDataSource CreateDataSource(string? database, string? host, int? port, string? user, string? password)
    {
        var connection = new SqliteConnectionStringBuilder { ForeignKeys = true };

        if (database is null)
        {
            connection.DataSource = $"cube-memory-{Guid.NewGuid():N}";
            connection.Mode = SqliteOpenMode.Memory;
            connection.Cache = SqliteCacheMode.Shared;
        }
        else
        {
            connection.DataSource = Path.GetFullPath(database);
        }

        return SqliteFactory.Instance.CreateDataSource(connection.ToString());
    }

    // An in-memory database lives as long as one connection to it stays open
    public override IDisposable? OpenKeeperConnection(DbDataSource dataSource, string? database) =>
        database is null ? dataSource.OpenConnection() : null;

    public override object? ToParameterValue(object? value) => value switch
    {
        decimal number => (double)number,
        _ => base.ToParameterValue(value),
    };

    public override SqlStatement HasTable(string table) =>
        new("SELECT 1 FROM sqlite_master WHERE type IN ('table', 'view') AND name = @p0", [table]);

    public override SqlStatement HasField(string table, string field) =>
        new("SELECT 1 FROM pragma_table_info(@p0) WHERE name = @p1", [table, field]);
}
