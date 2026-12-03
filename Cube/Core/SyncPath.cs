namespace Cube.Core;

// A method written once for both paths takes `bool async`: called with false, every step it awaits completes
// synchronously, so the task it returns is already done and reading it never blocks a thread
static class SyncPath
{
    public static T Result<T>(ValueTask<T> task) =>
        task.IsCompleted
            ? task.GetAwaiter().GetResult()
            : throw new InvalidOperationException("A synchronous call reached an asynchronous step: a `bool async` method awaited something it should have run synchronously");

    public static void Wait(ValueTask task)
    {
        if (!task.IsCompleted)
            throw new InvalidOperationException("A synchronous call reached an asynchronous step: a `bool async` method awaited something it should have run synchronously");

        task.GetAwaiter().GetResult();
    }
}
