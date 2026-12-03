using System.Globalization;

namespace Cube.Env.Sessions;

public sealed class SessionNamespace
{
    readonly Dictionary<string, object?> values;

    internal SessionNamespace(Dictionary<string, object?> values) => this.values = values;

    public IReadOnlyDictionary<string, object?> Values => values;

    public object? Get(string key, object? @default = null) => values.TryGetValue(key, out var value) ? value : @default;

    public T? Get<T>(string key) => Get(key) switch
    {
        null => default,
        T typed => typed,
        var other => (T)Convert.ChangeType(other, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), CultureInfo.InvariantCulture),
    };

    public bool Has(string key) => values.ContainsKey(key);

    public void Set(string key, object? value) => values[key] = value;

    public void Unset(params IEnumerable<string> keys)
    {
        foreach (var key in keys)
            values.Remove(key);
    }

    public void Clear() => values.Clear();
}
