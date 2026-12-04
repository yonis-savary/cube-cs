using Cube.Web;

namespace Cube.Cli.Commands.Unix;

public sealed class Serve : Command
{
    public override string Scope => "unix";

    public override string Description => "Serve the socket routes of your application on a unix socket (unix:serve /run/shop.sock)";

    public override string Manual => """
        unix:serve <path>

        Serve, on the unix socket <path>, the routes that the SocketServerSetup listeners declare, not those of the application
        """;

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } socketPath)
            return Abort("A socket path is needed, e.g. unix:serve /run/shop.sock");

        new UnixSocketServer(socketPath).Serve().GetAwaiter().GetResult();
        return 0;
    }
}
