using System.Data.Common;
using Cube.Core;
using Cube.Data.Sql.Builders;
using Cube.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Data.Sql;

[Shared]
public sealed class Database : Component<Database>, IHasDefaultInstance<Database>, IDisposable
{
    readonly DbDataSource dataSource;
    readonly IDisposable? keeperConnection;
    readonly AsyncLocal<PinnedConnection?> pinned = new();
    readonly AsyncLocal<bool> dryRunMode = new();

    public Database(
        string driver = DatabaseDrivers.Sqlite,
        string? database = null,
        string? host = null,
        int? port = null,
        string? user = null,
        string? password = null,
        QueryBuilder? builder = null)
    {
        Driver = driver.Trim().ToLowerInvariant();
        Name = database;
        Host = host;
        Port = port;
        User = user;
        Builder = builder ?? FindBuilder(Driver);

        dataSource = Builder.CreateDataSource(database, host, port, user, password);
        keeperConnection = Builder.OpenKeeperConnection(dataSource, database);
    }

    public static Database GetDefaultInstance()
    {
        var configuration = DatabaseConfiguration.Resolve();
        return new Database(configuration.Driver, configuration.Database, configuration.Host, configuration.Port, configuration.User, configuration.Password);
    }

    public string Driver { get; }

    public string? Name { get; }

    public string? Host { get; }

    public int? Port { get; }

    public string? User { get; }

    public QueryBuilder Builder { get; }

    public bool IsInTransaction => pinned.Value?.Transaction is not null;

    public bool IsDryRun => dryRunMode.Value;

    public SqlStatement Build(string sql, params IReadOnlyList<object?> context) => Builder.Interpolate(sql, context);

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Query(string sql, params IReadOnlyList<object?> context) => Query(Build(sql, context));

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Query(SqlStatement statement)
    {
        var (columns, rows) = Read(statement);
        return rows
            .Select(row => (IReadOnlyDictionary<string, object?>)columns.Select((column, index) => (column, row[index])).ToDictionary(pair => pair.column, pair => pair.Item2))
            .ToList();
    }

    public int Exec(string sql, params IReadOnlyList<object?> context) => Exec(Build(sql, context));

    public int Exec(SqlStatement statement) => IsDryRun ? 0 : Run(statement, command => command.ExecuteNonQuery());

    public object? Scalar(string sql, params IReadOnlyList<object?> context) => Scalar(Build(sql, context));

    public object? Scalar(SqlStatement statement) =>
        IsDryRun ? null : Run(statement, command => command.ExecuteScalar() is var value && value is DBNull ? null : value);

    public object? Insert(SqlStatement statement, string primaryKey) =>
        IsDryRun ? null : Run(statement, command => Builder.ExecuteInsert(command, primaryKey) is var id && id is DBNull ? null : id);

    public (IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows) Read(SqlStatement statement)
    {
        if (IsDryRun)
            return ([], []);

        return Run(statement, command =>
        {
            using var reader = command.ExecuteReader();
            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
            var rows = new List<object?[]>();

            while (reader.Read())
                rows.Add(Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? null : reader.GetValue(index)).ToArray());

            return ((IReadOnlyList<string>)columns, (IReadOnlyList<object?[]>)rows);
        });
    }

    public bool HasTable(string table) => DryRun(() => Query(Builder.HasTable(table)).Count > 0, false);

    public bool MissingTable(string table) => !HasTable(table);

    public bool HasField(string table, string field) => DryRun(() => Query(Builder.HasField(table, field)).Count > 0, false);

    public T DryRun<T>(Func<T> callback, bool enable = true)
    {
        var original = dryRunMode.Value;
        dryRunMode.Value = enable;
        try
        {
            return callback();
        }
        finally
        {
            dryRunMode.Value = original;
        }
    }

    public void DryRun(Action callback, bool enable = true) => DryRun(() =>
    {
        callback();
        return true;
    }, enable);

    public T WithConnection<T>(Func<Database, T> callback)
    {
        if (pinned.Value is not null)
            return callback(this);

        using var connection = dataSource.OpenConnection();
        pinned.Value = new PinnedConnection(connection);
        try
        {
            return callback(this);
        }
        finally
        {
            pinned.Value = null;
        }
    }

    public void WithConnection(Action<Database> callback) => WithConnection(database =>
    {
        callback(database);
        return true;
    });

    public T Transaction<T>(Func<Database, T> callback) =>
        pinned.Value is { Transaction: not null } open
            ? RunInSavepoint(open, callback)
            : WithConnection(_ => RunInTransaction(pinned.Value!, callback));

    public void Transaction(Action<Database> callback) => Transaction(database =>
    {
        callback(database);
        return true;
    });

    public TransactionResult<T> SafeTransaction<T>(Func<Database, T> callback) =>
        TransactionResult<T>.FromCallback(() => Transaction(callback));

    public TransactionResult<bool> SafeTransaction(Action<Database> callback) =>
        TransactionResult<bool>.FromCallback(() =>
        {
            Transaction(callback);
            return true;
        });

    internal DbConnection OpenConnection() => dataSource.OpenConnection();

    public void Dispose()
    {
        keeperConnection?.Dispose();
        dataSource.Dispose();
    }

    T RunInTransaction<T>(PinnedConnection open, Func<Database, T> callback)
    {
        using var started = open.Connection.BeginTransaction();
        open.Transaction = started;
        open.Depth = 1;

        try
        {
            var value = callback(this);
            started.Commit();
            return value;
        }
        catch (Exception cause)
        {
            RollBack(started.Rollback, cause);
            throw;
        }
        finally
        {
            open.Transaction = null;
        }
    }

    T RunInSavepoint<T>(PinnedConnection open, Func<Database, T> callback)
    {
        var savepoint = $"cube_savepoint_{open.Depth}";
        open.Transaction!.Save(savepoint);
        open.Depth++;

        try
        {
            var value = callback(this);
            open.Transaction!.Release(savepoint);
            return value;
        }
        catch (Exception cause)
        {
            RollBack(() => open.Transaction!.Rollback(savepoint), cause);
            throw;
        }
        finally
        {
            open.Depth--;
        }
    }

    static void RollBack(Action rollBack, Exception cause)
    {
        try
        {
            rollBack();
        }
        catch (Exception rollBackError)
        {
            // The callback's exception is the cause the caller needs, a failed rollback must not replace it
            Logger.Instance.LogError(rollBackError, "Could not roll back after {Cause}", cause.Message);
        }
    }

    T Run<T>(SqlStatement statement, Func<DbCommand, T> action)
    {
        if (pinned.Value is { } open)
        {
            using var command = CreateCommand(open.Connection, open.Transaction, statement);
            return action(command);
        }

        using var connection = dataSource.OpenConnection();
        using var standalone = CreateCommand(connection, null, statement);
        return action(standalone);
    }

    DbCommand CreateCommand(DbConnection connection, DbTransaction? openTransaction, SqlStatement statement)
    {
        var command = connection.CreateCommand();
        command.CommandText = statement.Sql;
        command.Transaction = openTransaction;

        for (var index = 0; index < statement.Parameters.Count; index++)
            Builder.AddParameter(command, SqlStatement.ParameterName(index), statement.Parameters[index]);

        return command;
    }

    static QueryBuilder FindBuilder(string driver) =>
        Bunch.FromExtends<QueryBuilder>().First(builder => builder.Supports(driver))
            ?? throw new InvalidOperationException($"Could not find a query builder for the [{driver}] driver: extend QueryBuilder and answer Supports(\"{driver}\")");

    sealed class PinnedConnection(DbConnection connection)
    {
        public DbConnection Connection { get; } = connection;

        public DbTransaction? Transaction { get; set; }

        public int Depth { get; set; }
    }
}
