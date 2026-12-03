namespace Cube.Cli.Commands;

public sealed class Help : Command
{
    public override string Description => "Print the list of available commands, or the manual of one (cube:help migrate:rollback)";

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } identifier)
            return PrintCommands();

        if (CommandLine.Find(identifier) is [var command, ..])
        {
            Terminal.Print(command.Manual.Split('\n'));
            return 0;
        }

        Terminal.PrintError($"Command [{identifier}] not found", "");
        PrintCommands();
        return 1;
    }

    static int PrintCommands()
    {
        Terminal.Print("Here is the list of the commands you can launch", "");
        Terminal.Table([.. CommandLine.Commands().Select(command => (IReadOnlyList<string>)[command.FullIdentifier, command.Description])], ["Name", "Description"]);
        return 0;
    }
}
