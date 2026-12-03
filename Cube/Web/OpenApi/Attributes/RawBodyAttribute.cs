namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RawBodyAttribute(string mimeType = "application/octet-stream") : Attribute
{
    public string MimeType { get; } = mimeType;

    public string? Description { get; init; }
}
