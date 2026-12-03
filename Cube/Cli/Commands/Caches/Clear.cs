using Cube.Env.Caches;

namespace Cube.Cli.Commands.Caches;

public sealed class Clear : Command
{
    public override string Scope => "cache";

    public override string Description => "Remove every entry of the application cache";

    public override int Execute(Args args)
    {
        var removed = Cache.Instance.Clear();
        Terminal.Print($"{removed.Count} cache entries removed");
        return 0;
    }
}
