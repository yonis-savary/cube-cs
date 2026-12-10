namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Class)]
public sealed class MapKeysAttribute(params string[] keys) : Attribute
{
    public IReadOnlyList<string> Keys { get; } = keys;
}
