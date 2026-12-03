using System.Text.Json.Nodes;
using Cube.Data.Dtos;

namespace Cube.Cli.Commands.Make;

public sealed class Dto : Command
{
    public override string Scope => "make";

    public override string Description => "Generate C# records from a JSON sample (file, URL or JSON text)";

    public override string Manual => """
        make:dto <file|url|json> --name <Record> [--directory <path>] [--namespace <namespace>] [--header "Name: value"...]

        Write one record per object of the sample: the root record, and one record per nested object,
        named after its parent and its key (Order, OrderCustomer, OrderCustomerAddress)

        --name           Name of the root record, starting with an uppercase letter
        -d, --directory  The directory to write them in, relative to the working directory (Integration/Dtos by default)
        -n, --namespace  Their namespace, derived from the directory inside the project by default
        --header         Header sent when fetching the sample from a URL (repeat it to send several)
        """;

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } location)
            return Abort("A JSON sample is needed: a file, an http(s) URL or the JSON text itself");
        if (args.GetValue(@long: "name") is not { } rootName)
            return Abort("--name is needed, the name of the root record, e.g. --name Order");
        if (!DtoNames.IsTypeName(rootName))
            return Abort($"--name [{rootName}] is not a record name starting with an uppercase letter");

        var (document, error) = JsonDocuments.Read(location, args.GetValues(@long: "header"), acceptsInlineJson: true);
        if (error is not null)
            return Abort(error);
        if (document is not JsonObject sample)
            return Abort("The sample is a JSON list: give one of its objects");

        var target = SourceDirectory.FromArgs(args, Path.Combine("Integration", "Dtos"));
        foreach (var file in new RecordWriter(target.Namespace, FullIdentifier).Write(new SampleSource(rootName, sample).ToClasses(), target.Path))
            Terminal.Print($"Written file {file}");

        return 0;
    }
}
