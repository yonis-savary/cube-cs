using Cube.Cli;
using Cube.Cli.Commands.Key;
using Cube.Helpers;

namespace Cube.Tests.Cli;

public sealed class SayHello : Command
{
    public override string Manual => "cube:say-hello [name]\n\nGreets someone";

    public override int Execute(Args args)
    {
        Terminal.Print($"Hello {args.GetValue(@default: "world")} !");
        return args.Has("f", "fail") ? 3 : 0;
    }
}

public sealed class CommandLineTests
{
    [Fact]
    public void DerivesTheIdentifierFromTheClass()
    {
        var command = new SayHello();

        Assert.Equal("say-hello", command.Name);
        Assert.Equal("cube", command.Scope);
        Assert.Equal("cube:say-hello", command.FullIdentifier);
        Assert.Equal("Please write a help section for this command", command.Description);
        Assert.Equal("key:generate", new Generate().FullIdentifier);
    }

    [Theory]
    [InlineData("cube:say-hello")]
    [InlineData("say-hello")]
    public void RunsACommandByItsIdentifierOrItsName(string identifier)
    {
        var (status, output, _) = Run(identifier, "Lyon", "--fail");

        Assert.Equal(3, status);
        Assert.Equal("Hello Lyon !\n", output);
    }

    [Fact]
    public void ListsTheCommandsWhenNoneAnswers()
    {
        var (status, output, error) = Run("cube:nothing");

        Assert.Equal(1, status);
        Assert.Contains("No command found with identifier [cube:nothing]", error);
        Assert.Contains("cube:say-hello", output);
        Assert.Contains("migrate:rollback", output);
    }

    [Fact]
    public void AsksForTheFullIdentifierWhenSeveralCommandsAnswer()
    {
        var (status, output, error) = Run("generate");

        Assert.Equal(1, status);
        Assert.Contains("Several commands answer [generate]", error);
        Assert.Contains("key:generate", output);
        Assert.Contains("models:generate", output);
    }

    [Fact]
    public void PrintsTheManualOfACommand()
    {
        var (status, output, _) = Run("cube:help", "say-hello");

        Assert.Equal(0, status);
        Assert.Equal("cube:say-hello [name]\n\nGreets someone\n", output);
        Assert.Equal(1, Run("cube:help", "cube:nothing").Status);
    }

    [Fact]
    public void PrintsHelloWorld()
    {
        Assert.Equal("Hello World !\n", Run("cube:hello-world").Output);
    }

    [Fact]
    public void GeneratesAnAppKey()
    {
        var output = Run("key:generate").Output.Trim();

        Assert.StartsWith("APP_KEY=", output);
        Assert.Equal(44, EnvironmentHelpers.AppKey(output["APP_KEY=".Length..]).Length);
    }

    [Fact]
    public void AlignsATable()
    {
        var output = new StringWriter();

        new Terminal(output, TextWriter.Null).Table([["migrate:rollback", "Revert"], ["web:serve", "Serve"]], ["Name", "Description"]);

        Assert.Equal("Name              Description\nmigrate:rollback  Revert\nweb:serve         Serve\n", output.ToString());
    }

    internal static (int Status, string Output, string Error) Run(params string[] argv)
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var status = Terminal.WithInstance(new Terminal(output, error), () => CommandLine.Run(argv));
        return (status, output.ToString(), error.ToString());
    }
}
