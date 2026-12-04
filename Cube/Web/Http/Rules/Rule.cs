using Cube.Core;

namespace Cube.Web.Http.Rules;

public abstract class Rule
{
    public const string MetaType = "type";
    public const string MetaMin = "min-value";
    public const string MetaMax = "max-value";
    public const string MetaEnum = "enum-value";
    public const string MetaFormat = "format";
    public const string MetaModel = "model";

    readonly List<ValidationStep> steps = [];
    readonly Dictionary<string, object?> metadata = [];

    public bool IsNullable { get; internal set; }

    public bool IsOptional { get; internal set; }

    public bool HasDefault { get; private set; }

    public IReadOnlyDictionary<string, object?> Metadata => metadata;

    public ValidationReturn Validate(object? value, string? key = null) => SyncPath.Result(ValidateCore(false, value, key));

    public Task<ValidationReturn> ValidateAsync(object? value, string? key = null) => ValidateCore(true, value, key).AsTask();

    protected internal virtual ValueTask<ValidationReturn> ValidateCore(bool async, object? value, string? key) => RunSteps(async, value, new ValidationReturn(), key);

    protected ValueTask<ValidationReturn> RunSteps(bool async, object? value, ValidationReturn result, string? key) => Run(async, steps, value, result, key);

    // The steps stop at the first failed check, so a later step can trust what an earlier one checked
    protected static async ValueTask<ValidationReturn> Run(bool async, IEnumerable<ValidationStep> steps, object? value, ValidationReturn result, string? key)
    {
        foreach (var step in steps)
        {
            value = await step.Run(async, value, result, key ?? "value");
            if (!result.IsValid)
                break;
        }

        result.Result = value;
        return result;
    }

    internal void AddStep(ValidationStep step) => steps.Add(step);

    internal void AddDefault(object? value)
    {
        steps.Insert(0, ValidationStep.Transformer(given => given ?? value));
        HasDefault = true;
    }

    internal void AddMetadata(IReadOnlyDictionary<string, object?> added)
    {
        foreach (var (name, value) in added)
            metadata[name] = value;
    }
}

public abstract class Rule<TSelf> : Rule where TSelf : Rule<TSelf>
{
    public TSelf WithCondition(Func<object?, bool> check, string errorMessage) => WithStep(ValidationStep.Checker(check, errorMessage));

    public TSelf WithCondition(Func<object?, bool> check, Func<object?, string> errorMessage) => WithStep(ValidationStep.Checker(check, errorMessage));

    public TSelf WithValueCondition(Func<object?, bool> check, string errorMessage) => WithCondition(value => value is null || check(value), errorMessage);

    public TSelf WithValueCondition(Func<object?, bool> check, Func<object?, string> errorMessage) => WithCondition(value => value is null || check(value), errorMessage);

    public TSelf WithTransformer(Func<object?, object?> transform) => WithStep(ValidationStep.Transformer(transform));

    public TSelf WithValueTransformer(Func<object?, object?> transform) => WithTransformer(value => value is null ? null : transform(value));

    public TSelf WithStep(ValidationStep step)
    {
        AddStep(step);
        return (TSelf)this;
    }

    public TSelf Default(object? value)
    {
        AddDefault(value);
        return (TSelf)this;
    }

    public TSelf Nullable(bool nullable = true)
    {
        IsNullable = nullable;
        return (TSelf)this;
    }

    public TSelf Optional(bool optional = true)
    {
        IsOptional = optional;
        return (TSelf)this;
    }

    public TSelf Required() => Optional(false);

    public TSelf WithMetadata(IReadOnlyDictionary<string, object?> added)
    {
        AddMetadata(added);
        return (TSelf)this;
    }
}
