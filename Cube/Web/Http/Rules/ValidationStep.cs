using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cube.Web.Http.Rules;

public sealed partial class ValidationStep
{
    readonly Func<object?, object?>? transformer;
    readonly Func<object?, bool>? checker;
    readonly Func<object?, string, string>? errorMessage;

    ValidationStep(Func<object?, object?>? transformer, Func<object?, bool>? checker, Func<object?, string, string>? errorMessage)
    {
        this.transformer = transformer;
        this.checker = checker;
        this.errorMessage = errorMessage;
    }

    public static ValidationStep Transformer(Func<object?, object?> transform) => new(transform, null, null);

    public static ValidationStep Checker(Func<object?, bool> check, string errorMessage) =>
        new(null, check, (value, key) => Interpolate(errorMessage, key, value));

    public static ValidationStep Checker(Func<object?, bool> check, Func<object?, string> errorMessage) =>
        new(null, check, (value, _) => errorMessage(value));

    public static string Describe(object? value) => value switch
    {
        null => "null",
        string text => text,
        bool boolean => boolean ? "true" : "false",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => JsonSerializer.Serialize(value),
    };

    internal object? Run(object? value, ValidationReturn result, string key)
    {
        if (transformer is not null)
            return transformer(value);

        if (!checker!(value))
            result.AddError(errorMessage!(value, key));

        return value;
    }

    static string Interpolate(string template, string key, object? value) =>
        Placeholder().Replace(template, match => match.Value == "{key}" ? key : Describe(value));

    [GeneratedRegex(@"\{(?:key|value)\}")]
    private static partial Regex Placeholder();
}
