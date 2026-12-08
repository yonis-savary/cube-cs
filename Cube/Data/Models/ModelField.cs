using System.Globalization;
using System.Text.Json;
using Cube.Data.Sql.Queries;
using Cube.Helpers;
using Cube.Web.Http.Rules;

namespace Cube.Data.Models;

public sealed class ModelField(string name)
{
    static readonly string[] TrueWords = ["1", "true", "t", "y", "yes", "on"];

    public string Name { get; } = Identifier.AssertColumn(name);

    public FieldType Type { get; private set; } = FieldType.String;

    public bool IsNullable { get; private set; } = true;

    public bool HasDefault { get; private set; }

    public object? DefaultValue { get; private set; }

    public bool DefaultIsExpression { get; private set; }

    public bool IsPrimaryKey { get; private set; }

    public bool IsAutoIncrement { get; private set; }

    public bool IsGenerated { get; private set; }

    public bool IsUnique { get; private set; }

    public int? Length { get; private set; }

    public int? DecimalDigits { get; private set; }

    public int? DecimalScale { get; private set; }

    public Type? ReferenceModel { get; private set; }

    public string? ReferenceTable { get; private set; }

    public string? ReferenceField { get; private set; }

    public OnDeleteBehavior? OnDelete { get; private set; }

    public bool HasReference => ReferenceTable is not null && ReferenceField is not null;

    public bool HoldsATime => Type is FieldType.Datetime or FieldType.Timestamp;

    public bool HoldsADate => Type == FieldType.Date || HoldsATime;

    public bool HoldsJson => Type is FieldType.Json or FieldType.Jsonb;

    public static IReadOnlyDictionary<string, ModelField> Collect(params IEnumerable<ModelField> fields) =>
        fields.ToDictionary(field => field.Name);

    public static ModelField Id(string name = "id") => Integer(name).AutoIncrement().PrimaryKey();

    public static ModelField String(string name, int? maximumLength = null) => new ModelField(name).OfType(FieldType.String).MaximumLength(maximumLength);

    public static ModelField Integer(string name) => new ModelField(name).OfType(FieldType.Integer);

    public static ModelField Float(string name) => new ModelField(name).OfType(FieldType.Float);

    public static ModelField Boolean(string name) => new ModelField(name).OfType(FieldType.Boolean);

    public static ModelField Decimal(string name, int? digits = null, int? scale = null) => new ModelField(name).OfType(FieldType.Decimal).Precision(digits, scale);

    public static ModelField Date(string name) => new ModelField(name).OfType(FieldType.Date);

    public static ModelField Datetime(string name) => new ModelField(name).OfType(FieldType.Datetime);

    public static ModelField Timestamp(string name) => new ModelField(name).OfType(FieldType.Timestamp);

    public static ModelField Json(string name) => new ModelField(name).OfType(FieldType.Json);

    public static ModelField Jsonb(string name) => new ModelField(name).OfType(FieldType.Jsonb);

    public ModelField OfType(FieldType type)
    {
        Type = type;
        return this;
    }

    public ModelField PrimaryKey(bool isPrimaryKey = true)
    {
        IsPrimaryKey = isPrimaryKey;
        return NotNull();
    }

    public ModelField AutoIncrement()
    {
        IsAutoIncrement = true;
        return this;
    }

    public ModelField Generated()
    {
        IsGenerated = true;
        return this;
    }

    public ModelField Unique()
    {
        IsUnique = true;
        return this;
    }

    public ModelField Nullable(bool nullable = true)
    {
        IsNullable = nullable;
        return this;
    }

    public ModelField NotNull() => Nullable(false);

    public ModelField MaximumLength(int? length)
    {
        Length = length;
        return this;
    }

    public ModelField Precision(int? digits = null, int? scale = null)
    {
        digits ??= 10;
        scale ??= 5;
        if (scale > digits)
            throw new ArgumentException($"Field [{Name}] has a decimal scale of {scale}, which exceeds its {digits} digits");

        DecimalDigits = digits;
        DecimalScale = scale;
        return this;
    }

    public ModelField Default(object? value)
    {
        DefaultValue = value;
        HasDefault = true;
        DefaultIsExpression = false;
        return this;
    }

    public ModelField DefaultExpression(string expression)
    {
        DefaultValue = expression;
        HasDefault = true;
        DefaultIsExpression = true;
        return this;
    }

    public ModelField WithoutDefault()
    {
        DefaultValue = null;
        HasDefault = false;
        DefaultIsExpression = false;
        return this;
    }

    public ModelField References<TModel>(string field) where TModel : Model<TModel>, IModelDescriptor, new()
    {
        ReferenceModel = typeof(TModel);
        return References(TModel.Table, field);
    }

    public ModelField References(string table, string field)
    {
        ReferenceTable = table;
        ReferenceField = field;
        return this;
    }

    public ModelField OnDeleteCascade()
    {
        OnDelete = OnDeleteBehavior.Cascade;
        return this;
    }

    public ModelField OnDeleteSetNull()
    {
        OnDelete = OnDeleteBehavior.SetNull;
        return this;
    }

    public object? Parse(object? value)
    {
        if (value is null)
            return null;

        try
        {
            return Type switch
            {
                FieldType.Integer => Convert.ToInt64(value, CultureInfo.InvariantCulture),
                FieldType.Float => Convert.ToDouble(value, CultureInfo.InvariantCulture),
                FieldType.Decimal => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
                FieldType.Boolean => value is bool boolean ? boolean : TrueWords.Contains(Convert.ToString(value, CultureInfo.InvariantCulture)!.ToLowerInvariant()),
                FieldType.String => value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture),
                FieldType.Date => ToDate(value),
                FieldType.Datetime or FieldType.Timestamp => ToTime(value, DateTimeConfiguration.Resolve().TimeZone),
                _ => value,
            };
        }
        catch (Exception exception) when (exception is InvalidCastException or OverflowException)
        {
            throw new FormatException($"Field [{Name}] ({Type}) cannot hold [{value}], a [{value.GetType().Name}]", exception);
        }
    }

    public object? FromStorage(object? value) => value switch
    {
        null => null,
        string json when HoldsJson => JsonHelpers.Parse(json),
        _ when HoldsJson => value,
        _ when HoldsATime => ToTime(value, TimeZoneInfo.Utc),
        _ => Parse(value),
    };

    public object? Format(object? value)
    {
        if (HoldsJson)
            return value is null ? null : JsonSerializer.Serialize(value);

        return Parse(value);
    }

    public object? ToOutput(object? value) => HoldsJson ? value : Parse(value) switch
    {
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime moment => DateTimeConfiguration.Resolve().Format(moment),
        // With its scale: SQLite gives back 120 for a 120.00 MySQL and Postgres keep, and the JSON must not depend on the driver
        decimal number when DecimalScale is { } scale => decimal.Round(number, scale, MidpointRounding.AwayFromZero).ToString($"F{scale}", CultureInfo.InvariantCulture),
        decimal number => number.ToString(CultureInfo.InvariantCulture),
        var parsed => parsed,
    };

    public Rule ToRule(bool? forceNullable = null)
    {
        var nullable = forceNullable ?? IsNullable;

        return Type switch
        {
            FieldType.Integer => Param.Integer(nullable),
            FieldType.Float => Param.Float(nullable),
            FieldType.Boolean => Param.Boolean(nullable),
            FieldType.Decimal => Param.String(true, nullable)
                .WithValueCondition(value => decimal.TryParse((string)value!, NumberStyles.Number, CultureInfo.InvariantCulture, out _), "{key} must be a decimal number, got {value}"),
            FieldType.Date => Param.Date(nullable),
            FieldType.Datetime or FieldType.Timestamp => Param.Datetime(nullable),
            FieldType.Json or FieldType.Jsonb => new Param(nullable).WithMetadata(new Dictionary<string, object?> { [Rule.MetaType] = "any" }),
            _ => Param.String(false, nullable),
        };
    }

    public Rule ToResponseRule(DateTimeConfiguration? configuration = null)
    {
        if (!HoldsATime)
            return ToRule();
        configuration ??= DateTimeConfiguration.Resolve();

        return configuration.IsRfc3339 ? ToRule() : Param.String(false, IsNullable);
    }

    DateOnly ToDate(object value) => value switch
    {
        DateOnly date => date,
        DateTime moment => DateOnly.FromDateTime(moment),
        DateTimeOffset moment => DateOnly.FromDateTime(moment.Date),
        string text => DateOnly.ParseExact(text.Length > 10 ? text[..10] : text, "yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => throw new FormatException($"Field [{Name}] holds a date, it cannot hold a [{value.GetType().Name}]"),
    };

    DateTime ToTime(object value, TimeZoneInfo zoneOfUnqualifiedTimes) => value switch
    {
        DateTime moment => DateTimeConfiguration.ToUniversalTime(moment, zoneOfUnqualifiedTimes),
        DateTimeOffset moment => moment.UtcDateTime,
        DateOnly date => DateTimeConfiguration.ToUniversalTime(date.ToDateTime(TimeOnly.MinValue), zoneOfUnqualifiedTimes),
        // AdjustToUniversal gives a time with an offset as UTC, and one without as unspecified
        string text => ToTime(DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), zoneOfUnqualifiedTimes),
        _ => throw new FormatException($"Field [{Name}] holds a date with a time, it cannot hold a [{value.GetType().Name}]"),
    };
}
