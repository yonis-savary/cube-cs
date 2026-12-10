namespace Cube.Web.OpenApi.Attributes;

public abstract class JsonExampleResponseAttribute : ResponseAttribute
{
    public string? Json { get; init; }

    public string[] NullableKeys { get; init; } = [];

    public string[] OptionalKeys { get; init; } = [];

    public string[] MapKeys { get; init; } = [];

    internal DeclaredKeys DeclaredKeys => new(NullableKeys, OptionalKeys, MapKeys);
}
