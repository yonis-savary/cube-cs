namespace Cube.Cli;

public sealed class Args
{
    readonly Dictionary<string, List<string>> values = [];

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Values =>
        values.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value);

    public static Args FromArgv(IEnumerable<string> argv)
    {
        var args = new Args();
        string? current = null;
        var locked = false;

        foreach (var arg in argv)
        {
            if (arg == "--")
            {
                locked = true;
                current = null;
                continue;
            }

            var isOption = !locked && arg.StartsWith('-') && arg != "-";
            if (!isOption)
            {
                args.AddValue(current, arg);
                continue;
            }

            if (arg.Split('=', 2) is [var option, var value])
            {
                args.AddValue(option, value);
                current = null;
                continue;
            }

            current = arg;
            args.AddParameter(arg);
        }

        return args;
    }

    public Args AddParameter(string? parameter)
    {
        Slot(parameter);
        return this;
    }

    public Args AddValue(string? parameter, string value)
    {
        Slot(parameter).Add(value);
        return this;
    }

    public bool Has(string? @short = null, string? @long = null) =>
        Keys(@short, @long).Any(values.ContainsKey);

    public IReadOnlyList<string> GetValues(string? @short = null, string? @long = null)
    {
        if (@short is null && @long is null)
            return values.GetValueOrDefault("") ?? [];

        return [.. Keys(@short, @long).SelectMany(key => values.GetValueOrDefault(key) ?? [])];
    }

    public string? GetValue(string? @short = null, string? @long = null, string? @default = null) =>
        GetValues(@short, @long).FirstOrDefault() ?? @default;

    public override string ToString() =>
        string.Join(" ", values.Select(pair => string.Join(" ", pair.Value.Prepend(pair.Key).Where(part => part.Length > 0))));

    List<string> Slot(string? parameter)
    {
        parameter ??= "";
        if (!values.TryGetValue(parameter, out var slot))
            values[parameter] = slot = [];

        return slot;
    }

    static IEnumerable<string> Keys(string? @short, string? @long)
    {
        if (@short is not null)
            yield return @short.StartsWith('-') ? @short : $"-{@short}";
        if (@long is not null)
            yield return @long.StartsWith("--", StringComparison.Ordinal) ? @long : $"--{@long}";
    }
}
