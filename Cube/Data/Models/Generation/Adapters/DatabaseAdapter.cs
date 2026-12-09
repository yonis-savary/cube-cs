using System.Globalization;
using System.Text.RegularExpressions;
using Cube.Data.Sql;

namespace Cube.Data.Models.Generation.Adapters;

public abstract partial class DatabaseAdapter(Database database)
{
    // Longest first: a DATETIME column also starts with DATE, an INTERVAL with INT
    static readonly (string SqlType, FieldType Type)[] SqlTypes = new (string, FieldType)[]
    {
        ("INT", FieldType.Integer), ("INT2", FieldType.Integer), ("INT4", FieldType.Integer), ("INT8", FieldType.Integer),
        ("INTEGER", FieldType.Integer), ("TINYINT(1)", FieldType.Boolean), ("TINYINT", FieldType.Integer),
        ("SMALLINT", FieldType.Integer), ("MEDIUMINT", FieldType.Integer), ("BIGINT", FieldType.Integer),
        ("UNSIGNED BIG INT", FieldType.Integer), ("CHARACTER", FieldType.String), ("VARCHAR", FieldType.String),
        ("VARYING CHARACTER", FieldType.String), ("NCHAR", FieldType.String), ("NATIVE CHARACTER", FieldType.String),
        ("NVARCHAR", FieldType.String), ("TEXT", FieldType.String), ("TINYTEXT", FieldType.String),
        ("MEDIUMTEXT", FieldType.String), ("LONGTEXT", FieldType.String), ("CLOB", FieldType.String), ("BLOB", FieldType.String),
        ("REAL", FieldType.Float), ("DOUBLE", FieldType.Float), ("DOUBLE PRECISION", FieldType.Float), ("FLOAT", FieldType.Float),
        ("NUMERIC", FieldType.Float), ("DECIMAL", FieldType.Decimal), ("BOOLEAN", FieldType.Boolean), ("BOOL", FieldType.Boolean),
        ("DATE", FieldType.Date), ("DATETIME", FieldType.Datetime), ("TIMESTAMP", FieldType.Timestamp),
        ("JSON", FieldType.Json), ("JSONB", FieldType.Jsonb),
        ("INTERVAL", FieldType.String), ("INT4RANGE", FieldType.String), ("INT8RANGE", FieldType.String),
        ("INT4MULTIRANGE", FieldType.String), ("INT8MULTIRANGE", FieldType.String), ("DATERANGE", FieldType.String),
        ("DATEMULTIRANGE", FieldType.String),
    }.OrderByDescending(entry => entry.Item1.Length).ToArray();

    protected Database Database { get; } = database;

    public abstract bool Supports(string driver);

    public static DatabaseAdapter ForDatabase(Database database) =>
        Bunch.FromExtends<DatabaseAdapter>(database).First(adapter => adapter.Supports(database.Driver))
            ?? throw new InvalidOperationException($"Could not find a model generation adapter for the [{database.Driver}] driver: extend DatabaseAdapter and answer Supports(\"{database.Driver}\")");

    public IReadOnlyList<TableSchema> ReadTables() =>
        [.. ListTables().Order(StringComparer.Ordinal).Select(ReadTable)];

    protected abstract IEnumerable<string> ListTables();

    protected abstract IReadOnlyList<ForeignKey> ListForeignKeys(string table);

    protected abstract IReadOnlyList<ColumnDescription> ListColumns(string table);

    protected virtual FieldType GetFieldType(string sqlType)
    {
        var upper = sqlType.Trim().ToUpperInvariant();
        return SqlTypes.FirstOrDefault(entry => upper.StartsWith(entry.SqlType, StringComparison.Ordinal)) is { SqlType: not null } match
            ? match.Type
            : FieldType.String;
    }

    // A quoted literal where '' escapes a quote, optionally cast by PostgreSQL ('none'::character varying)
    protected static string? UnquoteLiteral(string literal)
    {
        var quoted = QuotedLiteral().Match(literal);
        if (quoted.Success)
            return quoted.Groups[1].Value.Replace("''", "'");

        var isNull = literal.Equals("NULL", StringComparison.OrdinalIgnoreCase) || literal.StartsWith("NULL::", StringComparison.OrdinalIgnoreCase);
        return isNull ? null : literal;
    }

    protected static string? Text(object? value) => value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    protected static int? Number(object? value) => value is null ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    protected static OnDeleteBehavior? ToOnDelete(object? rule) => Text(rule)?.ToUpperInvariant() switch
    {
        "CASCADE" => OnDeleteBehavior.Cascade,
        "SET NULL" => OnDeleteBehavior.SetNull,
        _ => null,
    };

    TableSchema ReadTable(string table)
    {
        var foreignKeys = ListForeignKeys(table);
        var columns = ListColumns(table);
        var fields = columns.Select(column => ToModelField(column, foreignKeys.FirstOrDefault(foreignKey => foreignKey.Column == column.Name))).ToList();

        return new TableSchema(table, fields, columns.FirstOrDefault(column => column.IsPrimaryKey)?.Name, foreignKeys);
    }

    ModelField ToModelField(ColumnDescription column, ForeignKey? foreignKey)
    {
        var field = new ModelField(column.Name).OfType(GetFieldType(column.SqlType)).Nullable(column.IsNullable);

        if (field.Type == FieldType.String && (column.Length ?? ReadLength(column.SqlType)) is { } length)
            field.MaximumLength(length);
        if (field.Type == FieldType.Decimal && ReadPrecision(column) is ({ } digits, var scale))
            field.Precision(digits, scale);
        if (column.IsPrimaryKey)
            field.PrimaryKey();
        if (column.IsAutoIncrement)
            field.AutoIncrement();
        if (column.IsGenerated)
            field.Generated();
        if (column.DefaultExpression is { } expression)
            field.DefaultExpression(WrapExpression(expression));
        else if (column.DefaultLiteral is { } literal)
            field.Default(field.HoldsADate ? literal : field.FromStorage(literal));
        if (foreignKey is not null)
            ApplyReference(field, foreignKey);

        return field;
    }

    static void ApplyReference(ModelField field, ForeignKey foreignKey)
    {
        field.References(foreignKey.ReferencedTable, foreignKey.ReferencedColumn);
        if (foreignKey.OnDelete == OnDeleteBehavior.Cascade)
            field.OnDeleteCascade();
        if (foreignKey.OnDelete == OnDeleteBehavior.SetNull)
            field.OnDeleteSetNull();
    }

    // The schemas give a computed default back without the parentheses MySQL and SQLite require around anything but a keyword
    static string WrapExpression(string expression)
    {
        expression = expression.Trim();
        return TimeKeyword().IsMatch(expression) ? expression : $"({expression})";
    }

    static int? ReadLength(string sqlType) =>
        LengthSuffix().Match(sqlType) is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    static (int? Digits, int? Scale) ReadPrecision(ColumnDescription column)
    {
        if (column.Digits is not null)
            return (column.Digits, column.Scale ?? 0);

        var match = PrecisionSuffix().Match(column.SqlType);
        return match.Success
            ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))
            : (null, null);
    }

    [GeneratedRegex(@"^'((?:[^']|'')*)'(::.+)?$", RegexOptions.Singleline)]
    private static partial Regex QuotedLiteral();

    [GeneratedRegex(@"^(CURRENT_TIMESTAMP|CURRENT_DATE|CURRENT_TIME|LOCALTIMESTAMP|LOCALTIME)(\(\d*\))?$", RegexOptions.IgnoreCase)]
    private static partial Regex TimeKeyword();

    [GeneratedRegex(@"^\s*[a-z ]+\(\s*(\d+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex LengthSuffix();

    [GeneratedRegex(@"\(\s*(\d+)\s*,\s*(\d+)\s*\)")]
    private static partial Regex PrecisionSuffix();
}
