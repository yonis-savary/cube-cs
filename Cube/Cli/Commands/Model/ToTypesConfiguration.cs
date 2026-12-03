using Cube.Env;
using Cube.Env.Configuration;

namespace Cube.Cli.Commands.Model;

public sealed class ToTypesConfiguration(string? outputFile = null) : ConfigurationElement<ToTypesConfiguration>
{
    public string OutputFile { get; } = outputFile is null ? Storage.Instance.GetPath("cube-types.ts") : Path.GetFullPath(outputFile);
}
