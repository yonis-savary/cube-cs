namespace Cube.Core;

public sealed class Scope
{
    static readonly AsyncLocal<Scope?> current = new();

    public static Scope Application { get; } = new(null);

    public static Scope Current => current.Value ?? Application;

    readonly Scope? parent;
    readonly Dictionary<Type, object> instances = [];
    readonly Lock instancesLock = new();

    Scope(Scope? parent) => this.parent = parent;

    public bool IsApplication => parent is null;

    public static T Run<T>(Func<T> callback)
    {
        var previous = current.Value;
        current.Value = new Scope(Current);
        try
        {
            return callback();
        }
        finally
        {
            current.Value = previous;
        }
    }

    public static void Run(Action callback) => Run(() =>
    {
        callback();
        return true;
    });

    public static async Task<T> RunAsync<T>(Func<Task<T>> callback)
    {
        var previous = current.Value;
        current.Value = new Scope(Current);
        try
        {
            return await callback();
        }
        finally
        {
            current.Value = previous;
        }
    }

    public static Task RunAsync(Func<Task> callback) => RunAsync(async () =>
    {
        await callback();
        return true;
    });

    // For a lifetime no callback can wrap, such as a test from its constructor to its Dispose()
    public static IDisposable Begin()
    {
        var previous = current.Value;
        current.Value = new Scope(Current);
        return new Ending(previous);
    }

    public T Provide<T>(T instance) where T : notnull
    {
        Provide(typeof(T), instance);
        return instance;
    }

    public void Provide(Type type, object instance)
    {
        lock (instancesLock)
            instances[type] = instance;
    }

    public object? Find(Type type, Scope? boundary = null)
    {
        for (var scope = this; scope is not null; scope = scope.parent)
        {
            if (scope.TryGet(type, out var instance))
                return instance;
            if (scope.parent is not null && scope.parent == boundary)
                return null;
        }

        return null;
    }

    public object GetOrAdd(Type type, Func<object> factory)
    {
        if (TryGet(type, out var existing))
            return existing;

        var created = factory();
        lock (instancesLock)
            return instances.TryAdd(type, created) ? created : instances[type];
    }

    bool TryGet(Type type, out object instance)
    {
        lock (instancesLock)
            return instances.TryGetValue(type, out instance!);
    }

    sealed class Ending(Scope? previous) : IDisposable
    {
        public void Dispose() => current.Value = previous;
    }
}
