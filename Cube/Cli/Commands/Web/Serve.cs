using Cube.Web;

namespace Cube.Cli.Commands.Web;

public sealed class Serve : Command
{
    public override string Scope => "web";

    public override string Description => "Serve your application, on localhost:<port> when a port is given (web:serve 8000)";

    public override string Manual => """
        web:serve [port]

        Serve your application with Kestrel. Without a port, Kestrel reads its addresses from ASPNETCORE_URLS
        """;

    public override int Execute(Args args)
    {
        var port = args.GetValue();
        Server.Run(port is null ? [] : ["--urls", $"http://localhost:{port}"]).GetAwaiter().GetResult();
        return 0;
    }
}
