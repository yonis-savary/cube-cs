namespace Cube.Core;

public abstract class Component<TSelf> where TSelf : Component<TSelf>
{
    public static TSelf Instance => (TSelf)Ambient.InstanceOf(typeof(TSelf));

    public static bool HasInstance => Ambient.Find(typeof(TSelf)) is not null;

    public static void SetInstance(TSelf instance) => Ambient.OwnerOf(typeof(TSelf)).Provide(typeof(TSelf), instance);

    public static TResult WithInstance<TResult>(TSelf instance, Func<TResult> callback) =>
        Scope.Run(() =>
        {
            Scope.Current.Provide(typeof(TSelf), instance);
            return callback();
        });

    public static void WithInstance(TSelf instance, Action callback) =>
        Scope.Run(() =>
        {
            Scope.Current.Provide(typeof(TSelf), instance);
            callback();
        });

    public static Task<TResult> WithInstanceAsync<TResult>(TSelf instance, Func<Task<TResult>> callback) =>
        Scope.RunAsync(() =>
        {
            Scope.Current.Provide(typeof(TSelf), instance);
            return callback();
        });

    public TResult AsGlobalInstance<TResult>(Func<TResult> callback) => WithInstance((TSelf)this, callback);

    public void AsGlobalInstance(Action callback) => WithInstance((TSelf)this, callback);
}
