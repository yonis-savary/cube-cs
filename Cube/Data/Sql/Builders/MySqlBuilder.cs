using System.Data.Common;
using Cube.Data.Sql.Queries;
using MySqlConnector;

namespace Cube.Data.Sql.Builders;

public sealed class MySqlBuilder : QueryBuilder
{
    public override bool Supports(string driver) => driver == DatabaseDrivers.MySql;

    public override IReadOnlyList<char> IdentifierDelimiters => ['`'];

    public override string UnboundedLimit => "18446744073709551615";

    protected override string LastInsertIdQuery => "SELECT LAST_INSERT_ID()";

    public override DbDataSource CreateDataSource(string? database, string? host, int? port, string? user, string? password) =>
        new MySqlDataSource(new MySqlConnectionStringBuilder
        {
            Server = host ?? "localhost",
            Port = (uint)(port ?? 3306),
            Database = database ?? "",
            UserID = user ?? "",
            Password = password ?? "",
            CharacterSet = "utf8mb4",
            // PDO answers the rows an UPDATE changed, MySqlConnector the rows it matched unless told otherwise
            UseAffectedRows = true,
        }.ConnectionString);

    // Out of NO_BACKSLASH_ESCAPES mode, MySQL reads a backslash inside quotes as an escape character
    protected override string QuoteText(string text) => $"'{text.Replace("\\", "\\\\").Replace("'", "''")}'";

    public override SqlStatement HasTable(string table) =>
        new("SELECT 1 FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = @p0", [table]);

    public override SqlStatement HasField(string table, string field) =>
        new("SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @p0 AND column_name = @p1", [table, field]);

    protected override string GetValue(Query query, object? value, StatementParameters parameters)
    {
        var readsTheWrittenTable = value is Query subquery
            && query.Base.Type is QueryType.Update or QueryType.Delete
            && Reads(subquery, query.Base.Table);

        if (!readsTheWrittenTable)
            return base.GetValue(query, value, parameters);

        // MySQL refuses a subquery reading the table it writes (error 1093), unless a derived table materializes it first
        return $"(SELECT * FROM {base.GetValue(query, value, parameters)} AS {Quote("cube_written_table")})";
    }

    protected override string GetUpdates(Query query, StatementParameters parameters) =>
        string.Join(", ", query.UpdateFields.Select(field => $"{GetTable(field.Table)}.{field.Column} = {GetValue(query, field.Value, parameters)}"));

    static bool Reads(Query query, string table) =>
        query.Base.Table == table
            || query.Joins.Any(join => join.Table == table)
            || ConditionsRead(query.Conditions, table);

    static bool ConditionsRead(IEnumerable<Condition> conditions, string table) =>
        conditions.Any(condition => condition switch
        {
            ConditionGroup group => ConditionsRead(group.Conditions, table),
            FieldCondition { Value: Query subquery } => Reads(subquery, table),
            _ => false,
        });
}
