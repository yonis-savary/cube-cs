using System.Text.RegularExpressions;
using Cube.Core;

namespace Cube.Cli;

public abstract partial class Command
{
    public virtual string Description => "Please write a help section for this command";

    public virtual string Manual => $"{FullIdentifier} - No manual given";

    public virtual string Name => ToKebabCase(GetType().Name);

    public virtual string Scope => ToKebabCase(GetType().Namespace?.Split('.')[0] ?? GetType().Name);

    public string FullIdentifier => $"{Scope}:{Name}";

    protected static Terminal Terminal => Terminal.Instance;

    public static int Call<TCommand>(Args? args = null) where TCommand : Command =>
        Injector.Instance.Instanciate<TCommand>().Execute(args ?? new Args());

    public abstract int Execute(Args args);

    public bool Answers(string identifier) => identifier == FullIdentifier || identifier == Name;

    protected static int Abort(string message, int code = 1)
    {
        Terminal.PrintError(message);
        return code;
    }

    static string ToKebabCase(string name) => WordBoundary().Replace(name, "$1-$2").ToLowerInvariant();

    [GeneratedRegex("([a-z])([A-Z])")]
    private static partial Regex WordBoundary();
}
