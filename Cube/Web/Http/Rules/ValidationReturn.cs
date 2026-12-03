namespace Cube.Web.Http.Rules;

public sealed class ValidationReturn
{
    readonly List<string> messages = [];
    readonly Dictionary<string, ValidationReturn> children = [];

    public ValidationReturn(object? result = null) => Result = result;

    public object? Result { get; internal set; }

    public bool IsValid => messages.Count == 0 && children.Count == 0;

    public IReadOnlyList<string> Messages => messages;

    public IReadOnlyDictionary<string, ValidationReturn> Children => children;

    public object ToErrors() => children.Count == 0
        ? messages.ToArray()
        : children.ToDictionary(child => child.Key, child => child.Value.ToErrors());

    internal void AddError(string message) => messages.Add(message);

    internal void AddChildErrors(string key, ValidationReturn child) => children[key] = child;
}
