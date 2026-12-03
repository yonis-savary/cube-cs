using System.Reflection;

namespace Cube.Core;

public static class Ambient
{
    public static bool IsComponent(Type type) => Autoloader.Extends(type, typeof(Component<>));

    public static bool IsShared(Type componentType) => componentType.IsDefined(typeof(SharedAttribute), false);

    public static Scope OwnerOf(Type componentType) => IsShared(componentType) ? Scope.Application : Scope.Current;

    public static object? Find(Type componentType) =>
        Scope.Current.Find(componentType, IsShared(componentType) ? null : Scope.Application);

    public static object InstanceOf(Type componentType) =>
        Find(componentType) ?? OwnerOf(componentType).GetOrAdd(componentType, () => CreateDefaultInstance(componentType));

    static object CreateDefaultInstance(Type componentType)
    {
        if (!Autoloader.Implements(componentType, typeof(IHasDefaultInstance<>)))
            return Injector.Instance.Instanciate(componentType);

        var factory = componentType.GetMethod(nameof(IHasDefaultInstance<>.GetDefaultInstance), BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy, [])
            ?? throw new InvalidOperationException($"[{componentType.FullName}] implements IHasDefaultInstance but declares no public static GetDefaultInstance()");

        return factory.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [], null)!;
    }
}
