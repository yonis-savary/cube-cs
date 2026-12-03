using Cube.Env;
using Cube.Env.Configuration;
using Cube.Web.OpenApi.Security;

namespace Cube.Web.OpenApi;

public sealed class OpenApiConfiguration(
    string? outputFile = null,
    string title = "Application",
    string version = "0.0.1",
    IOpenApiSecurityScheme? securityScheme = null) : ConfigurationElement<OpenApiConfiguration>
{
    public string OutputFile { get; } = outputFile is null ? Storage.Instance.GetPath("openapi.json") : Path.GetFullPath(outputFile);

    public string Title { get; } = title;

    public string Version { get; } = version;

    public IOpenApiSecurityScheme? SecurityScheme { get; } = securityScheme;
}
