using System.Reflection;

namespace Cube.Core;

public static class Autoloader
{
    static readonly Lazy<Assembly[]> assemblies = new(LoadAssemblies);
    static readonly Lazy<Type[]> classes = new(LoadClasses);

    public static IReadOnlyList<Assembly> Assemblies => assemblies.Value;

    public static IReadOnlyList<Type> Classes => classes.Value;

    public static IEnumerable<Type> ClassesThatExtends(Type parent) => Classes.Where(type => Extends(type, parent));

    public static IEnumerable<Type> ClassesThatExtends<TParent>() => ClassesThatExtends(typeof(TParent));

    public static IEnumerable<Type> ClassesThatImplements(Type contract) => Classes.Where(type => Implements(type, contract));

    public static IEnumerable<Type> ClassesThatImplements<TContract>() => ClassesThatImplements(typeof(TContract));

    public static bool Extends(Type type, Type parent)
    {
        if (!parent.IsGenericTypeDefinition)
            return type != parent && parent.IsAssignableFrom(type);

        for (var ancestor = type.BaseType; ancestor is not null; ancestor = ancestor.BaseType)
            if (ancestor.IsGenericType && ancestor.GetGenericTypeDefinition() == parent)
                return true;

        return false;
    }

    public static bool Implements(Type type, Type contract) =>
        contract.IsGenericTypeDefinition
            ? type.GetInterfaces().Any(implemented => implemented.IsGenericType && implemented.GetGenericTypeDefinition() == contract)
            : type != contract && contract.IsInterface && contract.IsAssignableFrom(type);

    static Assembly[] LoadAssemblies()
    {
        var cube = typeof(Autoloader).Assembly;
        var found = new Dictionary<string, Assembly> { [cube.FullName!] = cube };

        if (Assembly.GetEntryAssembly() is { } entry)
            CollectAssembliesUsingCube(entry, cube.GetName().Name!, found);

        return [.. found.Values];
    }

    static void CollectAssembliesUsingCube(Assembly assembly, string cubeName, Dictionary<string, Assembly> found)
    {
        if (!found.TryAdd(assembly.FullName!, assembly))
            return;

        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            if (found.ContainsKey(reference.FullName) || !ReferencesCube(reference, cubeName))
                continue;

            CollectAssembliesUsingCube(Assembly.Load(reference), cubeName, found);
        }
    }

    static bool ReferencesCube(AssemblyName reference, string cubeName)
    {
        var isFramework = reference.Name is { } name && (name.StartsWith("System") || name.StartsWith("Microsoft") || name == "netstandard");
        return !isFramework && Assembly.Load(reference).GetReferencedAssemblies().Any(dependency => dependency.Name == cubeName);
    }

    static Type[] LoadClasses() =>
        Assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition)
            .ToArray();
}
