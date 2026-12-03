namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Class)]
public sealed class NullableKeysAttribute(params string[] keys) : Attribute
{
    public IReadOnlyList<string> Keys { get; } = keys;
}
