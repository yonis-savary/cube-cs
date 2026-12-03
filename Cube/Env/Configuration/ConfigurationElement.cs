using System.Reflection;

namespace Cube.Env.Configuration;

public abstract class ConfigurationElement
{
    public static ConfigurationElement ResolveType(Type elementType, Configuration? configuration = null, ConfigurationElement? @default = null)
    {
        configuration ??= Configuration.Instance;
        return configuration.Find(elementType) ?? @default ?? FromDefaults(elementType);
    }

    static ConfigurationElement FromDefaults(Type elementType)
    {
        var constructor = elementType.GetConstructors().FirstOrDefault(candidate => candidate.GetParameters().All(parameter => parameter.HasDefaultValue))
            ?? throw new InvalidOperationException($"[{elementType.Name}] has required options and no default: declare it in your configuration source");

        var defaults = constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray();
        return (ConfigurationElement)constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, defaults, null);
    }
}

public abstract class ConfigurationElement<TSelf> : ConfigurationElement where TSelf : ConfigurationElement<TSelf>
{
    public static TSelf Resolve(Configuration? configuration = null, TSelf? @default = null) =>
        (TSelf)ResolveType(typeof(TSelf), configuration, @default);
}
