namespace Cube.Web.Http.Rules;

public sealed class ObjectParam : Rule<ObjectParam>
{
    static readonly IReadOnlyDictionary<string, object?> Empty = new Dictionary<string, object?>();

    readonly OrderedDictionary<string, Rule> rules = [];

    public ObjectParam(Dictionary<string, Rule>? rules = null, bool nullable = false)
    {
        IsNullable = nullable;
        With(rules ?? []);
    }

    public IReadOnlyDictionary<string, Rule> Rules => rules;

    public ObjectParam With(Dictionary<string, Rule> added)
    {
        foreach (var (key, rule) in added)
            rules[key] = rule;

        return this;
    }

    public ObjectParam Without(params IEnumerable<string> keys)
    {
        foreach (var key in keys)
            rules.Remove(key);

        return this;
    }

    public ObjectParam WithOptionalKeys(params IEnumerable<string> keys) => SetOptional(keys, true);

    public ObjectParam WithRequiredKeys(params IEnumerable<string> keys) => SetOptional(keys, false);

    protected internal override async ValueTask<ValidationReturn> ValidateCore(bool async, object? value, string? key)
    {
        if (value is null && IsNullable)
            return new ValidationReturn();

        value ??= Empty;
        if (value is not IReadOnlyDictionary<string, object?> values)
            return await Run(async, [ValidationStep.Checker(_ => false, "{key} must be an object, got {value}")], value, new ValidationReturn(), key);

        var result = new ValidationReturn();
        var validated = new Dictionary<string, object?>();

        foreach (var (ruleKey, rule) in rules)
        {
            var isMissing = !values.ContainsKey(ruleKey) && !rule.HasDefault;
            if (isMissing && rule.IsOptional)
                continue;
            if (isMissing)
            {
                var missing = new ValidationReturn();
                missing.AddError($"{ruleKey} is required");
                result.AddChildErrors(ruleKey, missing);
                continue;
            }

            var child = await rule.ValidateCore(async, values.GetValueOrDefault(ruleKey), ruleKey);
            if (child.IsValid)
                validated[ruleKey] = child.Result;
            else
                result.AddChildErrors(ruleKey, child);
        }

        return result.IsValid ? await RunSteps(async, validated, result, key) : result;
    }

    ObjectParam SetOptional(IEnumerable<string> keys, bool optional)
    {
        foreach (var key in keys)
        {
            if (rules.TryGetValue(key, out var rule))
                rule.IsOptional = optional;
        }

        return this;
    }
}
