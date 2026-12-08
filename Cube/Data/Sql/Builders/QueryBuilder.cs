using System.Data.Common;
using System.Globalization;
using System.Text;
using Cube.Data.Models;
using Cube.Data.Sql.Queries;

namespace Cube.Data.Sql.Builders;

public abstract class QueryBuilder
{
    public abstract bool Supports(string driver);

    public abstract IReadOnlyList<char> IdentifierDelimiters { get; }

    public abstract string UnboundedLimit { get; }

    protected virtual string? RowIdentifier => null;

    public abstract DbDataSource CreateDataSource(string? database, string? host, int? port, string? user, string? password);

    public virtual IDisposable? OpenKeeperConnection(DbDataSource dataSource, string? database) => null;

    public abstract SqlStatement HasTable(string table);

    public abstract SqlStatement HasField(string table, string field);

    public string Quote(string identifier)
    {
        var delimiter = IdentifierDelimiters[0].ToString();
        return delimiter + identifier.Replace(delimiter, delimiter + delimiter) + delimiter;
    }

    public SqlStatement Interpolate(string sql, IReadOnlyList<object?> context)
    {
        var parameters = new StatementParameters();
        return parameters.ToStatement(Interpolate(sql, context, parameters));
    }

    protected string Interpolate(string sql, IReadOnlyList<object?> context, StatementParameters parameters)
    {
        if (context.Count == 0)
            return sql;

        var output = new StringBuilder(sql.Length);
        var used = 0;
        char? quote = null;

        for (var position = 0; position < sql.Length; position++)
        {
            var character = sql[position];
            var isPlaceholder = character == '{' && position + 1 < sql.Length && sql[position + 1] == '}';

            if (quote is not null && isPlaceholder)
                throw new ArgumentException($"The placeholder at position {position} of [{sql}] sits inside {quote}-quoted text: values are bound as parameters, put {{}} outside the quotes");
            if (quote is null && isPlaceholder)
            {
                if (used == context.Count)
                    throw new ArgumentException($"[{sql}] holds more {{}} placeholders than the {context.Count} values given");

                output.Append(parameters.Bind(context[used++]));
                position++;
                continue;
            }

            quote = NextQuoteState(quote, character);
            output.Append(character);
        }

        if (used != context.Count)
            throw new ArgumentException($"[{sql}] holds {used} {{}} placeholders, but {context.Count} values are given");

        return output.ToString();
    }

    // A doubled delimiter closes then reopens the quoted text, which leaves the state unchanged as a whole
    static char? NextQuoteState(char? quote, char character) => (quote, character) switch
    {
        (null, '\'' or '"' or '`') => character,
        ({ } open, _) when open == character => null,
        _ => quote,
    };

    public virtual void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = ToParameterValue(value) ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    public virtual object? ToParameterValue(object? value) => value switch
    {
        Model model => ToParameterValue(model.GetId()),
        Enum enumeration => Convert.ToInt64(enumeration, System.Globalization.CultureInfo.InvariantCulture),
        DateTimeOffset moment => DateTime.SpecifyKind(moment.UtcDateTime, DateTimeKind.Unspecified),
        DateTime { Kind: DateTimeKind.Local } moment => DateTime.SpecifyKind(moment.ToUniversalTime(), DateTimeKind.Unspecified),
        DateTime { Kind: DateTimeKind.Utc } moment => DateTime.SpecifyKind(moment, DateTimeKind.Unspecified),
        _ => value,
    };

    public virtual string Literal(object? value) => ToParameterValue(value) switch
    {
        null => "NULL",
        bool boolean => boolean ? "TRUE" : "FALSE",
        string text => QuoteText(text),
        DateTime moment => QuoteText(moment.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture)),
        DateOnly date => QuoteText(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        var other => throw new ArgumentException($"Cannot write a [{other.GetType().Name}] as a SQL literal, expected a string, a number, a boolean or a date"),
    };

    protected virtual string QuoteText(string text) => $"'{text.Replace("'", "''")}'";

    public virtual object? ExecuteInsert(DbCommand command, string primaryKey)
    {
        command.ExecuteNonQuery();
        using var lastInsertId = command.Connection!.CreateCommand();
        lastInsertId.Transaction = command.Transaction;
        lastInsertId.CommandText = LastInsertIdQuery;
        return lastInsertId.ExecuteScalar();
    }

    public virtual async Task<object?> ExecuteInsertAsync(DbCommand command, string primaryKey, CancellationToken cancellation = default)
    {
        await command.ExecuteNonQueryAsync(cancellation);
        await using var lastInsertId = command.Connection!.CreateCommand();
        lastInsertId.Transaction = command.Transaction;
        lastInsertId.CommandText = LastInsertIdQuery;
        return await lastInsertId.ExecuteScalarAsync(cancellation);
    }

    protected virtual string LastInsertIdQuery => throw new NotSupportedException($"[{GetType().Name}] does not know how to read the last inserted id");

    public SqlStatement Build(Query query)
    {
        var parameters = new StatementParameters();
        return parameters.ToStatement(Build(query, parameters));
    }

    public SqlStatement BuildCount(Query query)
    {
        var parameters = new StatementParameters();
        return parameters.ToStatement($"SELECT COUNT(*) AS __count FROM ({Build(query, parameters)}) AS __base");
    }

    protected string Build(Query query, StatementParameters parameters) => query.Base.Type switch
    {
        QueryType.Insert => BuildInsert(query, parameters),
        QueryType.Select => BuildSelect(query, parameters),
        QueryType.Update => BuildUpdate(query, parameters),
        QueryType.Delete => BuildDelete(query, parameters),
        _ => throw new ArgumentOutOfRangeException(nameof(query), query.Base.Type, "Unsupported query type"),
    };

    protected virtual string BuildInsert(Query query, StatementParameters parameters) =>
        Lines(
            $"INSERT INTO {GetTable(query.Base.Table)} {GetInsertFields(query)}",
            $"VALUES {string.Join(", ", query.InsertValues.Select(parameters.Bind))}");

    protected virtual string BuildSelect(Query query, StatementParameters parameters) =>
        Lines(
            $"SELECT {GetSelectFields(query)}",
            $"FROM {GetTable(query.Base.Table)}",
            GetJoins(query),
            GetConditions(query, query.Conditions, parameters),
            GetOrders(query),
            GetLimit(query));

    protected virtual string BuildUpdate(Query query, StatementParameters parameters) =>
        Lines(
            $"UPDATE {GetUpdateTables(query)}",
            $"SET {GetUpdates(query, parameters)}",
            GetUpdateConditions(query, parameters),
            GetOrders(query),
            GetLimit(query));

    protected virtual string BuildDelete(Query query, StatementParameters parameters)
    {
        var table = GetTable(query.Base.Table);
        var conditions = GetConditions(query, query.Conditions, parameters);

        if (RowIdentifier is not { } rowIdentifier)
            return Lines($"DELETE FROM {table}", conditions, GetOrders(query), GetLimit(query));
        if (query.Limit is null)
            return Lines($"DELETE FROM {table}", conditions);

        // Without DELETE ... LIMIT, the rows are picked through their physical identifier instead
        return Lines(
            $"DELETE FROM {table} WHERE {rowIdentifier} IN (SELECT {rowIdentifier} FROM {table}",
            conditions,
            GetOrders(query),
            $"{GetLimit(query)})");
    }

    public virtual string GetTable(string table) => Quote(table);

    protected virtual string GetSelectFields(Query query) =>
        query.SelectFields.Count == 0 ? "*" : string.Join(",\n ", query.SelectFields.Select(GetField));

    protected virtual string GetField(Field field)
    {
        var expression = field.Expression ?? $"{GetTable(field.Table!)}.{field.Column}";
        return field.Alias is null ? expression : $"{expression} AS {Quote(field.Alias)}";
    }

    protected virtual string GetInsertFields(Query query) =>
        $"({string.Join(", ", query.InsertFields.Select(Quote))})";

    protected virtual string GetUpdateTables(Query query) =>
        string.Join(", ", query.Joins.Select(join => join.Table).Prepend(query.Base.Table).Select(GetTable));

    protected virtual string GetUpdates(Query query, StatementParameters parameters) =>
        string.Join(", ", query.UpdateFields.Select(field => $"{field.Column} = {GetValue(query, field.Value, parameters)}"));

    // NULL stays a literal: MySQL and Postgres only accept "IS NULL", never "IS" followed by a parameter
    protected virtual string GetValue(Query query, object? value, StatementParameters parameters) => value switch
    {
        null => "NULL",
        Query subquery => $"({Build(subquery, parameters)})",
        _ => parameters.Bind(value),
    };

    protected virtual string GetFieldComparison(FieldComparison comparison) =>
        $"{GetTable(comparison.Source)}.{comparison.SourceColumn} {comparison.Operator} {GetTable(comparison.Target)}.{comparison.TargetColumn}";

    protected string GetConditions(Query query, IReadOnlyList<Condition> conditions, StatementParameters parameters)
    {
        var body = GetConditionsBody(query, conditions, parameters);
        return body.Length == 0 ? "" : $"WHERE {body}";
    }

    protected string GetConditionsBody(Query query, IReadOnlyList<Condition> conditions, StatementParameters parameters)
    {
        var body = new StringBuilder();
        var @operator = "AND";

        foreach (var condition in conditions)
        {
            if (condition is OrSeparator)
            {
                @operator = "OR";
                continue;
            }

            var rendered = GetCondition(query, condition, parameters);
            if (rendered.Length == 0)
                continue;

            body.Append(body.Length == 0 ? rendered : $" {@operator} {rendered}");
            @operator = "AND";
        }

        return body.ToString();
    }

    protected virtual string GetCondition(Query query, Condition condition, StatementParameters parameters) => condition switch
    {
        ConditionGroup group => GetConditionsBody(query, group.Conditions, parameters) is { Length: > 0 } body ? $"({body})" : "",
        FieldComparison comparison => GetFieldComparison(comparison),
        RawCondition raw => Interpolate(raw.Expression, raw.Values, parameters),
        FieldCondition field => string.Concat(
            field.Table is null ? "" : $"{GetTable(field.Table)}.",
            $"{field.Column} {field.Operator} {GetValue(query, field.Value, parameters)}",
            GetLikeEscape(field.Operator, parameters)),
        _ => throw new ArgumentException($"Unsupported condition [{condition.GetType().Name}]"),
    };

    protected virtual string GetLikeEscape(string @operator, StatementParameters parameters) =>
        @operator.Contains("LIKE") ? $" ESCAPE {parameters.Bind("\\")}" : "";

    protected virtual string GetUpdateConditions(Query query, StatementParameters parameters)
    {
        var conditions = GetConditionsBody(query, query.Conditions, parameters);
        var joins = string.Join(" AND ", query.Joins.Where(join => join.Condition is not null).Select(join => $"({GetFieldComparison(join.Condition!)})"));

        return (conditions.Length, joins.Length) switch
        {
            (0, 0) => "",
            (_, 0) => $"WHERE {conditions}",
            (0, _) => $"WHERE {joins}",
            _ => $"WHERE {conditions} AND {joins}",
        };
    }

    protected virtual string GetOrders(Query query) =>
        query.Orders.Count == 0
            ? ""
            : "ORDER BY " + string.Join(", ", query.Orders.Select(order => order.Table is null
                ? $"{Quote(order.FieldOrAlias)} {order.Direction}"
                : $"{GetTable(order.Table)}.{order.FieldOrAlias} {order.Direction}"));

    protected virtual string GetLimit(Query query)
    {
        if (query.Limit is not { } limit)
            return "";

        var count = limit.Count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? UnboundedLimit;
        return limit.Offset is { } offset and > 0 ? $"LIMIT {count} OFFSET {offset}" : $"LIMIT {count}";
    }

    protected virtual string GetJoins(Query query) =>
        string.Join("\n", query.Joins.Select(join => string.Concat(
            $"{join.Type} JOIN {GetTable(join.Table)}",
            join.Alias is null ? "" : $" AS {Quote(join.Alias)}",
            join.Condition is null ? "" : $" ON {GetFieldComparison(join.Condition)}")));

    static string Lines(params IEnumerable<string> lines) => string.Join("\n", lines.Where(line => line.Length > 0));
}
