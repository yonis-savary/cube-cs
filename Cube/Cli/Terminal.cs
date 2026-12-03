using Cube.Core;

namespace Cube.Cli;

public sealed class Terminal(TextWriter output, TextWriter error) : Component<Terminal>, IHasDefaultInstance<Terminal>
{
    public TextWriter Output { get; } = output;

    public TextWriter Error { get; } = error;

    public static Terminal GetDefaultInstance() => new(System.Console.Out, System.Console.Error);

    public void Print(params IEnumerable<string> lines)
    {
        foreach (var line in lines)
            Output.WriteLine(line);
    }

    public void PrintError(params IEnumerable<string> lines)
    {
        foreach (var line in lines)
            Error.WriteLine(line);
    }

    public void Table(IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<string>? headers = null)
    {
        var allRows = headers is null ? rows : [headers, .. rows];
        if (allRows.Count == 0)
            return;

        var widths = Enumerable.Range(0, allRows.Max(row => row.Count))
            .Select(column => allRows.Max(row => column < row.Count ? row[column].Length : 0))
            .ToArray();

        foreach (var row in allRows)
            Print(string.Join("  ", row.Select((cell, column) => cell.PadRight(widths[column]))).TrimEnd());
    }
}
