using Cube.Core;

namespace Cube.Env.Configuration;

[Shared]
public sealed class Configuration : Component<Configuration>, IHasDefaultInstance<Configuration>
{
    readonly Dictionary<Type, ConfigurationElement> elements = [];

    public Configuration(params IEnumerable<ConfigurationElement> elements)
    {
        foreach (var element in elements)
            Add(element);
    }

    public static Configuration GetDefaultInstance() => FromSources(Autoloader.ClassesThatExtends<ConfigurationSource>());

    public static Configuration FromSources(IEnumerable<Type> sourceTypes)
    {
        var sources = sourceTypes.ToArray();
        if (sources.Length > 1)
            throw new InvalidOperationException(
                $"Found {sources.Length} configuration sources [{string.Join(", ", sources.Select(source => source.FullName))}]: keep one, and have it return the elements of the others");

        return sources.Length == 0
            ? new Configuration()
            : FromSource((ConfigurationSource)Injector.Instance.Instanciate(sources[0]));
    }

    public static Configuration FromSource(ConfigurationSource source) => new(source.GetElements());

    public Configuration Add(ConfigurationElement element)
    {
        elements[element.GetType()] = element;
        return this;
    }

    public ConfigurationElement? Find(Type elementType) => elements.GetValueOrDefault(elementType);

    public TElement? Find<TElement>() where TElement : ConfigurationElement => (TElement?)Find(typeof(TElement));
}
