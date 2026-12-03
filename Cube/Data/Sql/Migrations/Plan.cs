using Cube.Data.Models;

namespace Cube.Data.Sql.Migrations;

public abstract class Plan(Database database)
{
    protected Database Database { get; } = database;

    public abstract bool Supports(string driver);

    public static Plan ForDatabase(Database database) =>
        Bunch.FromExtends<Plan>(database).First(plan => plan.Supports(database.Driver))
            ?? throw new InvalidOperationException($"Could not find a migration plan for the [{database.Driver}] driver: extend Plan and answer Supports(\"{database.Driver}\")");

    public virtual T Transaction<T>(Func<Database, T> callback) => Database.Transaction(callback);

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

    public abstract void Create(string table, IReadOnlyList<ModelField>? fields = null, string? additionalSql = null);

    public abstract void DropTable(string table);

    public abstract void DropConstraint(string table, string constraint);

    public abstract void DropColumn(string table, string column);

    public abstract void AlterColumn(string table, string column, ModelField newField);

    public abstract void AddColumn(string table, ModelField field);

    public abstract void AddForeignKey(string table, string column, string foreignTable, string foreignColumn, OnDeleteBehavior? onDelete = null);

    public abstract void AddUniqueIndex(string table, params IReadOnlyList<string> columns);

    public abstract void RenameField(string table, string oldName, string newName);

    public abstract void RenameTable(string oldName, string newName);
}
