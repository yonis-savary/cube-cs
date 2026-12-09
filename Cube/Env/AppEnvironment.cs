using System.Collections;
using System.Collections.Concurrent;
using Cube.Core;

namespace Cube.Env;

[Shared]
public sealed class AppEnvironment : Component<AppEnvironment>, IHasDefaultInstance<AppEnvironment>
{
    readonly ConcurrentDictionary<string, string> values;

    // The variables of the process win over a file, so that a forgotten .env never hides the configuration of a container
    readonly HashSet<string> processKeys;

    public AppEnvironment(string? file = null)
    {
        values = new ConcurrentDictionary<string, string>(
            Environment.GetEnvironmentVariables()
                .Cast<DictionaryEntry>()
                .Select(entry => KeyValuePair.Create((string)entry.Key, (string?)entry.Value ?? "")));
        processKeys = [.. values.Keys];

        if (file is not null)
            MergeWithFile(file);
    }

    public static AppEnvironment GetDefaultInstance() => new(".env");

    public AppEnvironment MergeWithFile(string file)
    {
        var path = Path.GetFullPath(file);
        if (!File.Exists(path))
            return this;

        foreach (var (key, value) in DotenvReader.Read(File.ReadAllText(path), path))
        {
            if (!processKeys.Contains(key))
                values[key] = value;
        }

        return this;
    }

    public string? Get(string key, string? @default = null) => values.GetValueOrDefault(key) ?? @default;

    public void Set(string key, string value) => values[key] = value;
}
