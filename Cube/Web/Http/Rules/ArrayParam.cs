using System.Globalization;

namespace Cube.Web.Http.Rules;

public sealed class ArrayParam : Rule<ArrayParam>
{
    readonly List<ValidationStep> shape = [ValidationStep.Checker(value => value is IReadOnlyList<object?>, "{key} must be a list, got {value}")];

    public ArrayParam(Rule childRule, bool nullable = false)
    {
        ChildRule = childRule;
        IsNullable = nullable;
    }

    public Rule ChildRule { get; }

    public ArrayParam MaxSize(int maxSize) =>
        WithSize(count => count <= maxSize, $"{{key}} must be an array with a maximum of {maxSize} items");

    public ArrayParam MinSize(int minSize) =>
        WithSize(count => count >= minSize, $"{{key}} must be an array with at least {minSize} items");

    public ArrayParam Size(int size) =>
        WithSize(count => count == size, $"{{key}} must be an array with exactly {size} items");

    protected internal override async ValueTask<ValidationReturn> ValidateCore(bool async, object? value, string? key)
    {
        if (value is null)
            return IsNullable
                ? new ValidationReturn()
                : await Run(async, [ValidationStep.Checker(_ => false, "{key} cannot be null")], value, new ValidationReturn(), key);

        var shapeReturn = await Run(async, shape, value, new ValidationReturn(), key);
        if (!shapeReturn.IsValid)
            return shapeReturn;

        var result = new ValidationReturn();
        var validated = new List<object?>();

        foreach (var (item, index) in ((IReadOnlyList<object?>)value).Select((item, index) => (item, index.ToString(CultureInfo.InvariantCulture))))
        {
            var child = await ChildRule.ValidateCore(async, item, $"{key}.{index}");
            if (child.IsValid)
                validated.Add(child.Result);
            else
                result.AddChildErrors(index, child);
        }

        return result.IsValid ? await RunSteps(async, validated, result, key) : result;
    }

    ArrayParam WithSize(Func<int, bool> check, string errorMessage)
    {
        shape.Add(ValidationStep.Checker(value => check(((IReadOnlyList<object?>)value!).Count), errorMessage));
        return this;
    }
}
