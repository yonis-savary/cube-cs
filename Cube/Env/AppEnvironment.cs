using System.Collections;
using System.Collections.Concurrent;
using Cube.Core;

namespace Cube.Env;

[Shared]
public sealed class AppEnvironment : Component<AppEnvironment>, IHasDefaultInstance<AppEnvironment>
{
    // The words Cube PHP turns into "1" and "" when it reads a .env file, kept so both read the same files alike
    static readonly IReadOnlyDictionary<string, string> Keywords = new Dictionary<string, string>
    {
        ["true"] = "1", ["on"] = "1", ["yes"] = "1",
        ["false"] = "", ["off"] = "", ["no"] = "", ["none"] = "", ["null"] = "",
    };

    readonly ConcurrentDictionary<string, string> values;

    public AppEnvironment(string? file = null)
    {
        values = new ConcurrentDictionary<string, string>(
            Environment.GetEnvironmentVariables()
                .Cast<DictionaryEntry>()
                .Select(entry => KeyValuePair.Create((string)entry.Key, (string?)entry.Value ?? "")));

        if (file is not null)
            MergeWithFile(file);
    }

    public static AppEnvironment GetDefaultInstance() => new(".env");

    public AppEnvironment MergeWithFile(string file)
    {
        var path = Path.GetFullPath(file);
        if (!File.Exists(path))
            return this;

        foreach (var (number, line) in File.ReadLines(path).Select((line, index) => (index + 1, line.Trim())))
        {
            if (line == "" || line.StartsWith('#'))
                continue;

            var separator = line.IndexOf('=');
            if (separator <= 0)
                throw new FormatException($"Cannot read [{path}] line {number}: expected KEY=value (the line is left out of this message, as it may hold a secret)");

            values[line[..separator].Trim()] = ToValue(line[(separator + 1)..].Trim());
        }

        return this;
    }

    public string? Get(string key, string? @default = null) => values.GetValueOrDefault(key) ?? @default;

    public void Set(string key, string value) => values[key] = value;

    static string ToValue(string raw)
    {
        var isQuoted = raw.Length >= 2 && (raw[0] == '"' || raw[0] == '\'') && raw[^1] == raw[0];
        if (isQuoted)
            return raw[1..^1];

        return Keywords.GetValueOrDefault(raw.ToLowerInvariant()) ?? raw;
    }
}
