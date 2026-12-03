namespace Cube.Cli.Commands.Routine;

public sealed class Generate : Command
{
    public override string Scope => "routine";

    public override string Description => "Print the crontab line running routine:launch every minute";

    public override int Execute(Args args)
    {
        var isDotnetHost = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet";
        var application = isDotnetHost ? $"\"{Environment.ProcessPath}\" \"{Environment.GetCommandLineArgs()[0]}\"" : $"\"{Environment.ProcessPath}\"";

        Terminal.Print(
            "Put this line in your crontab:",
            $"* * * * * cd \"{Directory.GetCurrentDirectory()}\" && {application} routine:launch");
        return 0;
    }
}
