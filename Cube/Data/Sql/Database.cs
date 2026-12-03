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

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Query(SqlStatement statement) => SyncPath.Result(QueryCore(false, statement, default));

    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> QueryAsync(string sql, params IReadOnlyList<object?> context) => QueryAsync(Build(sql, context));

    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> QueryAsync(SqlStatement statement, CancellationToken cancellation = default) =>
        QueryCore(true, statement, cancellation).AsTask();

    public int Exec(string sql, params IReadOnlyList<object?> context) => Exec(Build(sql, context));

    public int Exec(SqlStatement statement) => SyncPath.Result(ExecCore(false, statement, default));

    public Task<int> ExecAsync(string sql, params IReadOnlyList<object?> context) => ExecAsync(Build(sql, context));

    public Task<int> ExecAsync(SqlStatement statement, CancellationToken cancellation = default) => ExecCore(true, statement, cancellation).AsTask();

    public object? Scalar(string sql, params IReadOnlyList<object?> context) => Scalar(Build(sql, context));

    public object? Scalar(SqlStatement statement) => SyncPath.Result(ScalarCore(false, statement, default));

    public Task<object?> ScalarAsync(string sql, params IReadOnlyList<object?> context) => ScalarAsync(Build(sql, context));

    public Task<object?> ScalarAsync(SqlStatement statement, CancellationToken cancellation = default) => ScalarCore(true, statement, cancellation).AsTask();

    public object? Insert(SqlStatement statement, string primaryKey) => SyncPath.Result(InsertCore(false, statement, primaryKey, default));

    public Task<object?> InsertAsync(SqlStatement statement, string primaryKey, CancellationToken cancellation = default) =>
        InsertCore(true, statement, primaryKey, cancellation).AsTask();

    public (IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows) Read(SqlStatement statement) => SyncPath.Result(ReadCore(false, statement, default));

    public Task<(IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows)> ReadAsync(SqlStatement statement, CancellationToken cancellation = default) =>
        ReadCore(true, statement, cancellation).AsTask();

    public bool HasTable(string table) => SyncPath.Result(HasTableCore(false, table, default));

    public Task<bool> HasTableAsync(string table, CancellationToken cancellation = default) => HasTableCore(true, table, cancellation).AsTask();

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

    public T WithConnection<T>(Func<Database, T> callback) =>
        SyncPath.Result(WithConnectionCore(false, _ => ValueTask.FromResult(callback(this)), default));

    public void WithConnection(Action<Database> callback) => WithConnection(database =>
    {
        callback(database);
        return true;
    });

    public Task<T> WithConnectionAsync<T>(Func<Database, Task<T>> callback, CancellationToken cancellation = default) =>
        WithConnectionCore(true, async _ => await callback(this), cancellation).AsTask();

    public Task WithConnectionAsync(Func<Database, Task> callback, CancellationToken cancellation = default) =>
        WithConnectionAsync(async database =>
        {
            await callback(database);
            return true;
        }, cancellation);

    public T Transaction<T>(Func<Database, T> callback) =>
        SyncPath.Result(TransactionCore(false, _ => ValueTask.FromResult(callback(this)), default));

    public void Transaction(Action<Database> callback) => Transaction(database =>
    {
        callback(database);
        return true;
    });

    public Task<T> TransactionAsync<T>(Func<Database, Task<T>> callback, CancellationToken cancellation = default) =>
        TransactionCore(true, async _ => await callback(this), cancellation).AsTask();

    public Task TransactionAsync(Func<Database, Task> callback, CancellationToken cancellation = default) =>
        TransactionAsync(async database =>
        {
            await callback(database);
            return true;
        }, cancellation);

    public TransactionResult<T> SafeTransaction<T>(Func<Database, T> callback) =>
        TransactionResult<T>.FromCallback(() => Transaction(callback));

    public TransactionResult<bool> SafeTransaction(Action<Database> callback) =>
        TransactionResult<bool>.FromCallback(() =>
        {
            Transaction(callback);
            return true;
        });

    public void Dispose()
    {
        keeperConnection?.Dispose();
        dataSource.Dispose();
    }

    internal DbConnection OpenConnection() => dataSource.OpenConnection();

    internal async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> QueryCore(bool async, SqlStatement statement, CancellationToken cancellation)
    {
        var (columns, rows) = await ReadCore(async, statement, cancellation);
        return rows
            .Select(row => (IReadOnlyDictionary<string, object?>)columns.Select((column, index) => (column, row[index])).ToDictionary(pair => pair.column, pair => pair.Item2))
            .ToList();
    }

    internal ValueTask<int> ExecCore(bool async, SqlStatement statement, CancellationToken cancellation) =>
        IsDryRun
            ? ValueTask.FromResult(0)
            : Run(async, statement, async command => async ? await command.ExecuteNonQueryAsync(cancellation) : command.ExecuteNonQuery(), cancellation);

    internal ValueTask<object?> ScalarCore(bool async, SqlStatement statement, CancellationToken cancellation) =>
        IsDryRun
            ? ValueTask.FromResult<object?>(null)
            : Run(async, statement, async command => WithoutDbNull(async ? await command.ExecuteScalarAsync(cancellation) : command.ExecuteScalar()), cancellation);

    internal ValueTask<object?> InsertCore(bool async, SqlStatement statement, string primaryKey, CancellationToken cancellation) =>
        IsDryRun
            ? ValueTask.FromResult<object?>(null)
            : Run(async, statement, async command => WithoutDbNull(async ? await Builder.ExecuteInsertAsync(command, primaryKey, cancellation) : Builder.ExecuteInsert(command, primaryKey)), cancellation);

    internal ValueTask<(IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows)> ReadCore(bool async, SqlStatement statement, CancellationToken cancellation)
    {
        if (IsDryRun)
            return ValueTask.FromResult<(IReadOnlyList<string>, IReadOnlyList<object?[]>)>(([], []));

        return Run(async, statement, async command =>
        {
            var reader = async ? await command.ExecuteReaderAsync(cancellation) : command.ExecuteReader();
            try
            {
                var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
                var rows = new List<object?[]>();

                while (async ? await reader.ReadAsync(cancellation) : reader.Read())
                    rows.Add(Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? null : reader.GetValue(index)).ToArray());

                return ((IReadOnlyList<string>)columns, (IReadOnlyList<object?[]>)rows);
            }
            finally
            {
                await Release(async, reader);
            }
        }, cancellation);
    }

    async ValueTask<bool> HasTableCore(bool async, string table, CancellationToken cancellation)
    {
        // Checking the schema is a read even in a dry run
        var original = dryRunMode.Value;
        dryRunMode.Value = false;
        try
        {
            return (await QueryCore(async, Builder.HasTable(table), cancellation)).Count > 0;
        }
        finally
        {
            dryRunMode.Value = original;
        }
    }

    async ValueTask<T> WithConnectionCore<T>(bool async, Func<Database, ValueTask<T>> callback, CancellationToken cancellation)
    {
        if (pinned.Value is not null)
            return await callback(this);

        var connection = async ? await dataSource.OpenConnectionAsync(cancellation) : dataSource.OpenConnection();
        pinned.Value = new PinnedConnection(connection);
        try
        {
            return await callback(this);
        }
        finally
        {
            pinned.Value = null;
            await Release(async, connection);
        }
    }

    ValueTask<T> TransactionCore<T>(bool async, Func<Database, ValueTask<T>> callback, CancellationToken cancellation) =>
        pinned.Value is { Transaction: not null } open
            ? RunInSavepoint(async, open, callback, cancellation)
            : WithConnectionCore(async, _ => RunInTransaction(async, pinned.Value!, callback, cancellation), cancellation);

    async ValueTask<T> RunInTransaction<T>(bool async, PinnedConnection open, Func<Database, ValueTask<T>> callback, CancellationToken cancellation)
    {
        var started = async ? await open.Connection.BeginTransactionAsync(cancellation) : open.Connection.BeginTransaction();
        open.Transaction = started;
        open.Depth = 1;

        try
        {
            var value = await callback(this);
            if (async)
                await started.CommitAsync(cancellation);
            else
                started.Commit();

            return value;
        }
        catch (Exception cause)
        {
            await RollBack(async, () => started.Rollback(), () => started.RollbackAsync(CancellationToken.None), cause);
            throw;
        }
        finally
        {
            open.Transaction = null;
            await Release(async, started);
        }
    }

    async ValueTask<T> RunInSavepoint<T>(bool async, PinnedConnection open, Func<Database, ValueTask<T>> callback, CancellationToken cancellation)
    {
        var savepoint = $"cube_savepoint_{open.Depth}";
        if (async)
            await open.Transaction!.SaveAsync(savepoint, cancellation);
        else
            open.Transaction!.Save(savepoint);
        open.Depth++;

        try
        {
            var value = await callback(this);
            if (async)
                await open.Transaction!.ReleaseAsync(savepoint, cancellation);
            else
                open.Transaction!.Release(savepoint);

            return value;
        }
        catch (Exception cause)
        {
            await RollBack(async, () => open.Transaction!.Rollback(savepoint), () => open.Transaction!.RollbackAsync(savepoint, CancellationToken.None), cause);
            throw;
        }
        finally
        {
            open.Depth--;
        }
    }

    static async ValueTask RollBack(bool async, Action rollBack, Func<Task> rollBackAsync, Exception cause)
    {
        try
        {
            if (async)
                await rollBackAsync();
            else
                rollBack();
        }
        catch (Exception rollBackError)
        {
            // The callback's exception is the cause the caller needs, a failed rollback must not replace it
            Logger.Instance.LogError(rollBackError, "Could not roll back after {Cause}", cause.Message);
        }
    }

    async ValueTask<T> Run<T>(bool async, SqlStatement statement, Func<DbCommand, ValueTask<T>> action, CancellationToken cancellation)
    {
        if (pinned.Value is { } open)
        {
            var command = CreateCommand(open.Connection, open.Transaction, statement);
            try
            {
                return await action(command);
            }
            finally
            {
                await Release(async, command);
            }
        }

        var connection = async ? await dataSource.OpenConnectionAsync(cancellation) : dataSource.OpenConnection();
        try
        {
            var standalone = CreateCommand(connection, null, statement);
            try
            {
                return await action(standalone);
            }
            finally
            {
                await Release(async, standalone);
            }
        }
        finally
        {
            await Release(async, connection);
        }
    }

    // DisposeAsync() may really be asynchronous, which the synchronous path must not await
    static ValueTask Release<T>(bool async, T disposable) where T : IDisposable, IAsyncDisposable
    {
        if (async)
            return disposable.DisposeAsync();

        disposable.Dispose();
        return ValueTask.CompletedTask;
    }

    static object? WithoutDbNull(object? value) => value is DBNull ? null : value;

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
