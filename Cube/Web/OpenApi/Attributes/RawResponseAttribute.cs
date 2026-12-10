using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cube.Web.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed partial class RawResponseAttribute : JsonExampleResponseAttribute
{
    public string? File { get; init; }

    internal override JsonObject Describe(SchemaBuilder schemas)
    {
        var isJson = JsonMimeType().IsMatch(MimeType);
        if (Json is null && File is null && !isJson)
            return WithContent(new JsonObject { ["schema"] = new JsonObject { ["type"] = "string", ["format"] = "binary" } });
        if (Json is null && File is null)
            throw new InvalidOperationException($"A [{MimeType}] raw response needs its Json or its File");

        var data = JsonNode.Parse(Json ?? ReadFile(File!));
        return WithContent(new JsonObject { ["schema"] = schemas.FromExample(data, DeclaredKeys, $"The [{Status}] raw response", "its example") });
    }

    static string ReadFile(string file)
    {
        var path = Path.GetFullPath(file);
        return System.IO.File.Exists(path)
            ? System.IO.File.ReadAllText(path)
            : throw new InvalidOperationException($"The raw response file [{file}] does not exist, no file at [{path}]");
    }

    [GeneratedRegex(@"^application/(.+\+)?json$")]
    private static partial Regex JsonMimeType();
}
