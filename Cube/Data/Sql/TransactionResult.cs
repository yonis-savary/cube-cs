namespace Cube.Data.Sql;

public sealed class TransactionResult<TValue>
{
    TransactionResult(TValue? value, Exception? exception)
    {
        Value = value;
        Exception = exception;
    }

    public TValue? Value { get; }

    public Exception? Exception { get; }

    public bool IsSuccessful => Exception is null;

    public static TransactionResult<TValue> Success(TValue value) => new(value, null);

    public static TransactionResult<TValue> Failure(Exception exception) => new(default, exception);

    public static TransactionResult<TValue> FromCallback(Func<TValue> transaction)
    {
        try
        {
            return Success(transaction());
        }
        catch (Exception exception)
        {
            return Failure(exception);
        }
    }
}
