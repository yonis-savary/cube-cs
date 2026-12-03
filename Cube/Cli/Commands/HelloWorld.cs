namespace Cube.Cli.Commands;

public sealed class HelloWorld : Command
{
    public override string Description => "Simply prints \"Hello World !\" in the console";

    public override int Execute(Args args)
    {
        Terminal.Print("Hello World !");
        return 0;
    }
}
