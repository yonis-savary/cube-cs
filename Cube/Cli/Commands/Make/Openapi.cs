using System.Text.Json;
using Cube.Web.OpenApi;
using Cube.Web.Routing;

namespace Cube.Cli.Commands.Make;

public sealed class Openapi(OpenApiConfiguration configuration, Router router) : Command
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public override string Scope => "make";

    public override string Name => "openapi";

    public override string Description => "Describe every documented route in an OpenAPI 3.1 file (storage/openapi.json by default)";

    public override int Execute(Args args)
    {
        var document = new OpenApiGenerator(configuration).Generate(router, line => Terminal.Print(line));

        Directory.CreateDirectory(Path.GetDirectoryName(configuration.OutputFile)!);
        File.WriteAllText(configuration.OutputFile, document.ToJsonString(Indented));
        Terminal.Print($"Written file {configuration.OutputFile}");
        return 0;
    }
}
