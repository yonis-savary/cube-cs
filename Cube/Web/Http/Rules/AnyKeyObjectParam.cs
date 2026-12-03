namespace Cube.Web.Http.Rules;

public sealed class AnyKeyObjectParam : Rule<AnyKeyObjectParam>
{
    static readonly IReadOnlyDictionary<string, object?> Empty = new Dictionary<string, object?>();

    public AnyKeyObjectParam(Rule valueRule, bool nullable = false)
    {
        ValueRule = valueRule;
        IsNullable = nullable;
    }

    public Rule ValueRule { get; }

    public override ValidationReturn Validate(object? value, string? key = null)
    {
        if (value is null && IsNullable)
            return new ValidationReturn();

        value ??= Empty;
        if (value is not IReadOnlyDictionary<string, object?> values)
            return Run([ValidationStep.Checker(_ => false, "{key} must be an object, got {value}")], value, new ValidationReturn(), key);

        var result = new ValidationReturn();
        var validated = new Dictionary<string, object?>();

        foreach (var (subKey, subValue) in values)
        {
            var child = ValueRule.Validate(subValue, subKey);
            if (child.IsValid)
                validated[subKey] = child.Result;
            else
                result.AddChildErrors(subKey, child);
        }

        return result.IsValid ? RunSteps(validated, result, key) : result;
    }
}
