using System.Security.Cryptography;

namespace Cube.Cli.Commands.Key;

public sealed class Generate : Command
{
    public override string Scope => "key";

    public override string Description => "Print a random key to put in your .env as APP_KEY";

    public static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public override int Execute(Args args)
    {
        Terminal.Print($"APP_KEY={NewKey()}");
        return 0;
    }
}
