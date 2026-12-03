namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method)]
public sealed class EndpointAttribute(string summary) : Attribute
{
    public string Summary { get; } = summary;

    public string Description { get; init; } = "";

    public string? OperationId { get; init; }
}
