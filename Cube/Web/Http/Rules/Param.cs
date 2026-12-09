using System.Globalization;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Cube.Data.Models;
using Cube.Data.Sql;

namespace Cube.Web.Http.Rules;

public sealed partial class Param : Rule<Param>
{
    static readonly string[] TrueWords = ["on", "true", "yes", "1"];
    static readonly string[] FalseWords = ["off", "false", "no", "0"];

    public Param(bool nullable = false) : this(nullable, readsNullWord: false)
    {
    }

    // A form cannot send null: a typed rule reads the word "null" as null, which no number, boolean or date can be
    Param(bool nullable, bool readsNullWord)
    {
        IsNullable = nullable;
        if (readsNullWord)
            WithTransformer(value => value is string text && text.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : value);

        WithCondition(value => IsNullable || value is not null, "{key} cannot be null");
    }

    static Param Typed(bool nullable) => new(nullable, readsNullWord: true);

    public static Param Integer(bool nullable = false) =>
        Typed(nullable)
            .WithValueCondition(value => ToInteger(value) is not null, "{key} must be an integer, got {value}")
            .WithValueTransformer(value => ToInteger(value))
            .WithMetadata(Type("integer"));

    public static Param Float(bool nullable = false) =>
        Typed(nullable)
            .WithValueCondition(value => ToFloat(value) is not null, "{key} must be a float, got {value}")
            .WithValueTransformer(value => ToFloat(value))
            .WithMetadata(Type("float"));

    public static Param String(bool trim = true, bool nullable = false)
    {
        var rule = new Param(nullable)
            .WithValueCondition(IsScalar, "{key} must be a string, got {value}")
            .WithValueTransformer(value => ValidationStep.Describe(value));

        if (trim)
            rule.WithValueTransformer(value => ((string)value!).Trim());

        return rule.WithMetadata(Type("string"));
    }

    public static Param Boolean(bool nullable = false) =>
        Typed(nullable)
            .WithValueCondition(value => ToBoolean(value) is not null, "{key} must be a boolean, got {value}")
            .WithValueTransformer(ToBoolean)
            .WithMetadata(Type("boolean"));

    public static Param Email(bool nullable = false) =>
        new Param(nullable)
            .WithValueCondition(value => value is string text && MailAddress.TryCreate(text, out var address) && address.Address == text, "{key} must be an email, got {value}")
            .WithMetadata(Type("email"));

    public static Param Url(bool nullable = false, IEnumerable<string>? schemes = null)
    {
        string[] accepted = [.. schemes ?? ["http", "https"]];

        return new Param(nullable)
            .WithValueCondition(value => value is string text && IsUrl(text, accepted), $"{{key}} must be an URL ({string.Join(", ", accepted)}), got {{value}}")
            .WithMetadata(Type("string"));
    }

    public static Param Uuid(bool nullable = false) =>
        Typed(nullable)
            .WithValueCondition(value => value is string text && UuidPattern().IsMatch(text), "{key} must be an UUID, got [{value}]")
            .WithMetadata(Type("uuid"));

    public static Param Date(bool nullable = false) =>
        Typed(nullable)
            .WithValueCondition(value => value is string text && IsDate(text), "{key} must be a Date (yyyy-mm-dd, an existing day), got [{value}]")
            .WithMetadata(Type("date"));

    public static Param Datetime(bool nullable = false, bool addTimeIfMissing = false)
    {
        var rule = Typed(nullable);

        if (addTimeIfMissing)
            rule.WithValueTransformer(value => value is string text && DatePattern().IsMatch(text) ? $"{text} 00:00:00" : value);

        return rule
            .WithValueCondition(value => value is string text && IsDatetime(text),
                "{key} must be a datetime value (yyyy-mm-dd HH:MM:SS, or RFC 3339 as yyyy-mm-ddTHH:MM:SS+hh:mm, an existing day, HH=00-23, MM=00-59, SS=00-59), got [{value}]")
            .WithMetadata(Type("date-time"));
    }

    public static Param Model<TModel>(string? column = null, bool nullable = false, IEnumerable<string>? with = null, Database? database = null)
        where TModel : Model<TModel>, IModelDescriptor, new()
    {
        var (keyColumn, field) = ModelColumn<TModel>(column);

        return ExistsIn<TModel>((Param)field.ToRule(nullable), keyColumn, database)
            .WithStep(ValidationStep.Transformer(async (value, async) => value is null ? null : await FindIn<TModel>(async, keyColumn, value, with, database)));
    }

    public static Param Exists<TModel>(string? column = null, bool nullable = false, Database? database = null)
        where TModel : Model<TModel>, IModelDescriptor, new()
    {
        var (keyColumn, field) = ModelColumn<TModel>(column);

        return ExistsIn<TModel>((Param)field.ToRule(nullable), keyColumn, database);
    }

    static Param ExistsIn<TModel>(Param rule, string keyColumn, Database? database) where TModel : Model<TModel>, IModelDescriptor, new() =>
        rule
            .WithStep(ValidationStep.Checker(
                async (value, async) => value is null || await FindIn<TModel>(async, keyColumn, value, [], database) is not null,
                $"{{key}} must be a valid {keyColumn} in table {TModel.Table}, got {{value}}"))
            .WithMetadata(new Dictionary<string, object?> { [MetaType] = "model", [MetaModel] = typeof(TModel) });

    static ValueTask<Data.Models.Model?> FindIn<TModel>(bool async, string keyColumn, object value, IEnumerable<string>? with, Database? database) where TModel : Model<TModel>, IModelDescriptor, new() =>
        Data.Models.Model.FindWhereCore(async, typeof(TModel), new Dictionary<string, object?> { [keyColumn] = value }, with ?? [], database, default);

    public static ObjectParam Object(Dictionary<string, Rule>? rules = null, bool nullable = false) => new(rules, nullable);

    public static ArrayParam Array(Rule childRule, bool nullable = false) => new(childRule, nullable);

    public static AnyKeyObjectParam AnyKeyObject(Rule valueRule, bool nullable = false) => new(valueRule, nullable);

    public Param InArray<T>(params IEnumerable<T> values)
    {
        var accepted = values.ToArray();

        return WithValueCondition(value => TryConvert<T>(value, out var converted) && accepted.Contains(converted),
                $"{{key}} must be in values {string.Join(",", accepted)}, got {{value}}")
            .WithMetadata(new Dictionary<string, object?> { [MetaEnum] = accepted });
    }

    public Param IsBetween<T>(T min, T max, bool canBeEqual = true) where T : IComparable<T>
    {
        var check = canBeEqual
            ? (Func<T, bool>)(value => min.CompareTo(value) <= 0 && value.CompareTo(max) <= 0)
            : value => min.CompareTo(value) < 0 && value.CompareTo(max) < 0;
        var bounds = canBeEqual ? "can be equal" : "cannot be equal";

        return WithValueCondition(value => TryConvert<T>(value, out var converted) && check(converted),
                $"{{key}} must be between {min} and {max} ({bounds}), got {{value}}")
            .WithMetadata(new Dictionary<string, object?> { [MetaMin] = min, [MetaMax] = max });
    }

    static (string Column, ModelField Field) ModelColumn<TModel>(string? column) where TModel : Model<TModel>, IModelDescriptor, new()
    {
        column ??= TModel.PrimaryKey ?? throw new ArgumentException($"No column given, and [{typeof(TModel).Name}] declares no primary key");
        var field = TModel.Fields.GetValueOrDefault(column) ?? throw new ArgumentException($"[{typeof(TModel).Name}] has no [{column}] field");
        return (column, field);
    }

    static Dictionary<string, object?> Type(string type) => new() { [MetaType] = type };

    static bool IsScalar(object? value) =>
        value is string or bool or sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;

    static object? ToBoolean(object? value)
    {
        if (value is bool boolean)
            return boolean;
        if (!IsScalar(value))
            return null;

        var word = ValidationStep.Describe(value).ToLowerInvariant();
        return TrueWords.Contains(word) ? true : FalseWords.Contains(word) ? false : null;
    }

    static object? ToInteger(object? value) => value switch
    {
        long integer => integer,
        int or short or sbyte or byte or ushort or uint => Convert.ToInt64(value, CultureInfo.InvariantCulture),
        string text when IntegerPattern().IsMatch(text) && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };

    static object? ToFloat(object? value) => value switch
    {
        double number => number,
        float or decimal or long or int or short or sbyte or byte or ushort or uint or ulong => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        string text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) => parsed,
        _ => null,
    };

    static bool TryConvert<T>(object? value, out T converted)
    {
        converted = default!;
        if (value is T typed)
        {
            converted = typed;
            return true;
        }

        try
        {
            converted = (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture)!;
            return true;
        }
        catch (Exception exception) when (exception is InvalidCastException or FormatException or OverflowException)
        {
            return false;
        }
    }

    static bool IsDate(string text) =>
        DatePattern().IsMatch(text) && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    // Browsers and servers commonly stop at 2048 characters; the pattern runs in linear time, still
    // a body of several megabytes made of one field would hold a request for hundreds of milliseconds
    const int MaxUrlLength = 2048;

    static bool IsUrl(string text, string[] schemes)
    {
        if (text.Length > MaxUrlLength || !UrlPattern().IsMatch(text))
            return false;

        var scheme = SchemePattern().Match(text) is { Success: true } match ? match.Groups[1].Value : null;

        // Read without a scheme as http, so that a "javascript:" prefix cannot pass for a host
        return Uri.TryCreate(scheme is null ? $"http://{text}" : text, UriKind.Absolute, out _)
            && (scheme is null || schemes.Contains(scheme, StringComparer.OrdinalIgnoreCase));
    }

    static bool IsDatetime(string text)
    {
        var match = DatetimePattern().Match(text) is { Success: true } plain ? plain : Rfc3339Pattern().Match(text);
        if (!match.Success)
            return false;

        int Part(int index) => int.Parse(match.Groups[index].Value, CultureInfo.InvariantCulture);

        return IsDate($"{match.Groups[1].Value}-{match.Groups[2].Value}-{match.Groups[3].Value}")
            && Part(4) <= 23
            && Part(5) <= 59
            && Part(6) <= 59;
    }

    [GeneratedRegex(@"^-?\d+$")]
    private static partial Regex IntegerPattern();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2}) (\d{2}):(\d{2}):(\d{2})$")]
    private static partial Regex DatetimePattern();

    // RFC 3339 §5.6 date-time: optional fraction, mandatory offset, "T" and "Z" in any case
    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex Rfc3339Pattern();

    [GeneratedRegex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.IgnoreCase)]
    private static partial Regex UuidPattern();

    // An optional scheme, a host with a dot and a top-level domain, then an optional path and query
    [GeneratedRegex(@"^(.+?:\/\/)?[-a-zA-Z0-9@:%._\+~#=]{1,256}\.[a-zA-Z0-9()]{1,6}\b([-a-zA-Z0-9()@:%_\+.~#?&\/=]*)$")]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"^([a-zA-Z][a-zA-Z0-9+.\-]*):\/\/")]
    private static partial Regex SchemePattern();
}
