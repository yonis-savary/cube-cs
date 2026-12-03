using System.Text.Json.Nodes;
using Cube.Data.Dtos;

namespace Cube.Cli.Commands.Make;

public sealed class Integration : Command
{
    public override string Scope => "make";

    public override string Description => "Generate a typed HTTP client and its records from an OpenAPI document (JSON file or URL)";

    public override string Manual => """
        make:integration <openapi.json|url> [--directory <path>] [--namespace <namespace>] [--client-name <Name>] [--endpoint <endpoint>...] [--lenient] [--header "Name: value"...]

        Write a record per object schema in <Namespace>.Refs.Output to read responses, and in <Namespace>.Refs.Input for
        each schema a request sends, the inline bodies of each operation in <Namespace>.Http.Requests and .Http.Responses,
        and <Name>Client, with one async method per operation, reading its URL and credentials from <Name>Configuration

        -d, --directory  The directory to write them in, relative to the working directory (Integration/<document title> by default)
        -n, --namespace  Their namespace, derived from the directory inside the project by default
        --client-name    <Name> of <Name>Client and <Name>Configuration, the last segment of the namespace by default
        --endpoint       Only generate this operation and the schemas it uses, as an operationId or "METHOD /path" (repeatable)
        --lenient        Make every property optional and nullable, whatever the document declares as required
        --header         Header sent when fetching the document from a URL (repeatable)
        """;

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } location)
            return Abort("An OpenAPI document is needed: its file or its http(s) URL");

        var (document, error) = JsonDocuments.Read(location, args.GetValues(@long: "header"));
        if (error is not null)
            return Abort(error);

        var isOpenApi3 = document is JsonObject { } root && root["openapi"]?.ToString().StartsWith("3.", StringComparison.Ordinal) == true;
        if (!isOpenApi3)
            return Abort($"{location} is not an OpenAPI 3 document: expected an \"openapi\" field starting with 3.");

        var isUrl = location.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || location.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var source = new OpenApiSource(document!.AsObject(), args.GetValues(@long: "endpoint"), isUrl ? location : null);
        if (source.UnmatchedEndpoints() is { Count: > 0 } unmatched)
            return Abort($"No operation matches [{string.Join("], [", unmatched)}]: give an operationId or \"METHOD /path\"");

        var clientName = args.GetValue(@long: "client-name");
        if (clientName is not null && !DtoNames.IsTypeName(clientName))
            return Abort($"--client-name [{clientName}] is not a class name starting with an uppercase letter");

        var title = document["info"]?["title"]?.ToString() ?? "Api";
        var target = SourceDirectory.FromArgs(args, Path.Combine("Integration", DtoNames.PascalCase(title)));
        clientName ??= target.Namespace[(target.Namespace.LastIndexOf('.') + 1)..];

        var written = new RecordWriter(target.Namespace, FullIdentifier, args.Has(@long: "lenient")).Write(source.ToClasses(), target.Path)
            .Concat(new ClientWriter(target.Namespace, FullIdentifier, clientName).Write(source.ToClient(), target.Path));
        foreach (var file in written)
            Terminal.Print($"Written file {file}");

        return 0;
    }
}
