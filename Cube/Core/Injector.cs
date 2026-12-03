using System.Reflection;
using Cube.Env.Configuration;

namespace Cube.Core;

[Shared]
public sealed class Injector : Component<Injector>, IHasDefaultInstance<Injector>
{
    readonly Dictionary<Type, Func<Type?, object?>> provided = [];
    readonly Dictionary<Type, Func<Type?, IEnumerable<object?>>> providedVariadic = [];
    readonly Lock providedLock = new();

    public static Injector GetDefaultInstance() => new();

    public Injector Provide<T>(T value) => ProvideFactory<T>(_ => value);

    public Injector ProvideFactory<T>(Func<Type?, T> factory)
    {
        lock (providedLock)
            provided[typeof(T)] = caller => factory(caller);

        return this;
    }

    public Injector Provide<TContract, TImplementation>() where TImplementation : TContract
    {
        if (typeof(TContract) == typeof(TImplementation))
            throw new ArgumentException($"Cannot provide [{typeof(TContract).Name}] as itself: it would resolve forever");

        lock (providedLock)
            provided[typeof(TContract)] = _ => ResolveClass(typeof(TImplementation));

        return this;
    }

    public Injector ProvideVariadic<T>(IEnumerable<T> values) => ProvideVariadicFactory<T>(_ => values);

    public Injector ProvideVariadicFactory<T>(Func<Type?, IEnumerable<T>> factory)
    {
        lock (providedLock)
            providedVariadic[typeof(T)] = caller => factory(caller).Cast<object?>();

        return this;
    }

    public T Instanciate<T>(params object?[] arguments) => (T)Instanciate(typeof(T), arguments);

    public object Instanciate(Type type, params object?[] arguments)
    {
        if (FindProvided(type, null) is { } providedValue)
            return providedValue;

        var constructor = type.GetConstructors().MaxBy(candidate => candidate.GetParameters().Length)
            ?? throw new InvalidOperationException($"Cannot instanciate [{type.FullName}]: it has no public constructor");

        return constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, GetDependencies(constructor, arguments, type), null);
    }

    public object?[] GetDependencies(MethodBase method, object?[]? initialValues = null, Type? caller = null)
    {
        initialValues ??= [];
        caller ??= method.DeclaringType;

        return method.GetParameters()
            .Select(parameter => ResolveParameter(parameter, initialValues, caller))
            .ToArray();
    }

    object? ResolveParameter(ParameterInfo parameter, object?[] initialValues, Type? caller)
    {
        if (IsVariadic(parameter))
            return ResolveVariadic(parameter, caller);
        if (parameter.Position < initialValues.Length)
            return ResolveFromGivenValue(parameter, initialValues[parameter.Position]);

        return ResolveFromNothing(parameter, caller);
    }

    object? ResolveFromNothing(ParameterInfo parameter, Type? caller)
    {
        var type = parameter.ParameterType;

        if (FindProvided(type, caller) is { } providedValue)
            return providedValue;
        if (Scope.Current.Find(type) is { } ambient)
            return ambient;
        if (IsResolvableClass(type))
            return ResolveClass(type);
        if (parameter.HasDefaultValue)
            return parameter.DefaultValue;

        throw new InvalidOperationException(
            $"Cannot inject parameter [{parameter.Name}] of [{Describe(parameter.Member)}]: type [{type.Name}] is not provided, not a component, not a configuration element and not constructible, and the parameter has no default value");
    }

    static object? ResolveFromGivenValue(ParameterInfo parameter, object? value)
    {
        var isMisplaced = value is not null && !parameter.ParameterType.IsInstanceOfType(value);
        if (isMisplaced)
            throw new InvalidOperationException(
                $"Parameter [{parameter.Name}] of [{Describe(parameter.Member)}] is typed [{parameter.ParameterType.Name}] but receives a [{value!.GetType().Name}] at position {parameter.Position}");

        return value;
    }

    Array ResolveVariadic(ParameterInfo parameter, Type? caller)
    {
        var elementType = parameter.ParameterType.GetElementType()!;
        var values = FindProvidedVariadic(elementType, caller)
            ?? (elementType.IsInterface ? Autoloader.ClassesThatImplements(elementType) : Autoloader.ClassesThatExtends(elementType))
                .Select(type => ResolveClass(type))
                .ToArray();

        var array = Array.CreateInstance(elementType, values.Length);
        Array.Copy(values, array, values.Length);
        return array;
    }

    object ResolveClass(Type type)
    {
        if (Ambient.IsComponent(type))
            return Ambient.InstanceOf(type);
        if (Autoloader.Extends(type, typeof(ConfigurationElement)))
            return ConfigurationElement.ResolveType(type);

        return Instanciate(type);
    }

    object? FindProvided(Type type, Type? caller)
    {
        Func<Type?, object?>? factory;
        lock (providedLock)
            provided.TryGetValue(type, out factory);

        return factory?.Invoke(caller);
    }

    object?[]? FindProvidedVariadic(Type type, Type? caller)
    {
        Func<Type?, IEnumerable<object?>>? factory;
        lock (providedLock)
            providedVariadic.TryGetValue(type, out factory);

        return factory?.Invoke(caller).ToArray();
    }

    static bool IsVariadic(ParameterInfo parameter) =>
        parameter.ParameterType.IsArray && parameter.IsDefined(typeof(ParamArrayAttribute), false);

    static bool IsResolvableClass(Type type) =>
        type.IsClass
            && !type.IsAbstract
            && !type.IsArray
            && type != typeof(string)
            && !typeof(Delegate).IsAssignableFrom(type)
            && type.GetConstructors().Length > 0;

    static string Describe(MemberInfo member) => $"{member.DeclaringType?.Name}.{member.Name}";
}
