using System.Data.Common;
using Npgsql;
using NpgsqlTypes;

namespace Cube.Data.Sql.Builders;

public sealed class PostgresBuilder : QueryBuilder
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.Postgres;

    public override IReadOnlyList<char> IdentifierDelimiters => ['"'];

    public override string UnboundedLimit => "ALL";

    protected override string RowIdentifier => "ctid";

    public override DbDataSource CreateDataSource(string? database, string? host, int? port, string? user, string? password) =>
        NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder
        {
            Host = host ?? "localhost",
            Port = port ?? 5432,
            Database = database,
            Username = user,
            Password = password,
            Timezone = "UTC",
        });

    public override void AddParameter(DbCommand command, string name, object? value)
    {
        if (ToParameterValue(value) is not string text)
        {
            base.AddParameter(command, name, value);
            return;
        }

        // An untyped string lets the server infer its type, as it does for a quoted literal: "12" fills an integer, "{}" a jsonb
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Unknown) { Value = text });
    }

    public override object? ExecuteInsert(DbCommand command, string primaryKey)
    {
        command.CommandText += $"\nRETURNING {Quote(primaryKey)}";
        return command.ExecuteScalar();
    }

    public override Task<object?> ExecuteInsertAsync(DbCommand command, string primaryKey, CancellationToken cancellation = default)
    {
        command.CommandText += $"\nRETURNING {Quote(primaryKey)}";
        return command.ExecuteScalarAsync(cancellation);
    }

    public override SqlStatement HasTable(string table) =>
        new("SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = @p0", [table]);

    public override SqlStatement HasField(string table, string field) =>
        new("SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = @p0 AND column_name = @p1", [table, field]);
}
