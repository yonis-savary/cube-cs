using Cube.Cli.Commands;
using Cube.Cli.Commands.Web;
using Cube.Data;

namespace Cube.Cli;

public static class CommandLine
{
    public static IReadOnlyList<Command> Commands() => [.. Bunch.FromExtends<Command>().SortBy(command => command.FullIdentifier)];

    public static IReadOnlyList<Command> Find(string identifier) => [.. Commands().Where(command => command.Answers(identifier))];

    public static int Run(string[] argv)
    {
        if (argv.Length == 0)
            return Command.Call<Serve>();

        var identifier = argv[0];
        var commands = Find(identifier);

        if (commands.Count == 0)
        {
            Terminal.Instance.PrintError($"No command found with identifier [{identifier}]", "");
            Command.Call<Help>();
            return 1;
        }

        if (commands.Count > 1)
        {
            Terminal.Instance.PrintError($"Several commands answer [{identifier}], call the one you want by its full identifier", "");
            Terminal.Instance.Table([.. commands.Select(command => (IReadOnlyList<string>)[command.FullIdentifier, command.Description])], ["Full identifier", "Description"]);
            return 1;
        }

        return commands[0].Execute(Args.FromArgv(argv.Skip(1)));
    }
}
