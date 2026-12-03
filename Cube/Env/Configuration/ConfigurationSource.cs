namespace Cube.Env.Configuration;

public abstract class ConfigurationSource
{
    public abstract IEnumerable<ConfigurationElement> GetElements();
}
