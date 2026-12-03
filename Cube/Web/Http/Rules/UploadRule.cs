using System.Globalization;
using System.Text.RegularExpressions;

namespace Cube.Web.Http.Rules;

public sealed partial class UploadRule : Rule<UploadRule>
{
    public UploadRule(bool nullable = false) : this(nullable, null)
    {
    }

    UploadRule(bool nullable, Action<UploadRule>? reader)
    {
        IsNullable = nullable;
        reader?.Invoke(this);

        if (nullable)
            Default(null);
        else
            WithCondition(value => value is not null, "{key} upload is needed");

        WithValueCondition(value => value is Upload, "{key} must be an uploaded file");
    }

    public static UploadRule FromBase64(bool nullable = false) => new(nullable, rule => rule
        .WithValueCondition(value => DecodeBase64(value) is not null, "{key} must be a base64 encoded file, or a data URI")
        .WithValueCondition(value => HoldsItsDeclaredType(DecodeBase64(value)!.Value), value => DeclaredTypeError(DecodeBase64(value)!.Value))
        .WithValueTransformer(value => Upload.FromContent(DecodeBase64(value)!.Value.Bytes, "base64"))
        .WithMetadata(new Dictionary<string, object?> { [MetaType] = "base64" }));

    public static UploadRule FromRawBody(bool nullable = false) => new(nullable, rule => rule
        .WithTransformer(value => value is byte[] { Length: 0 } or "" ? null : value)
        .WithValueCondition(value => value is byte[] or string, "{key} must be a raw body")
        .WithValueTransformer(value => Upload.FromContent(value as byte[] ?? System.Text.Encoding.UTF8.GetBytes((string)value!), "body")));

    public UploadRule WithMimeType(string type) =>
        WithValueCondition(value => value is Upload upload && MimeTypes.FromFile(upload.TempName) == type, $"File must be of type {type}");

    public UploadRule WithMaxSize(long bytes) =>
        WithValueCondition(
            value => value is Upload upload && upload.Size <= bytes,
            value => $"Maximum file size is {PrettySize(bytes)} got {PrettySize(((Upload)value!).Size)}");

    static (byte[] Bytes, string? DeclaredType)? DecodeBase64(object? value)
    {
        if (value is not string text)
            return null;

        string? declaredType = null;
        if (DataUriPrefix().Match(text) is { Success: true } prefix)
        {
            declaredType = prefix.Groups[1].Value.ToLowerInvariant();
            text = text[prefix.Length..];
        }

        var standard = text.Replace('-', '+').Replace('_', '/');
        var padded = standard.PadRight(standard.Length + ((4 - (standard.Length % 4)) % 4), '=');
        var bytes = new byte[padded.Length];
        if (!Convert.TryFromBase64String(padded, bytes, out var written) || written == 0)
            return null;

        return (bytes[..written], declaredType);
    }

    static bool HoldsItsDeclaredType((byte[] Bytes, string? DeclaredType) decoded) =>
        decoded.DeclaredType is null || MimeTypes.FromContent(decoded.Bytes) == decoded.DeclaredType;

    static string DeclaredTypeError((byte[] Bytes, string? DeclaredType) decoded) =>
        $"The data URI declares [{decoded.DeclaredType}] but holds [{MimeTypes.FromContent(decoded.Bytes)}]";

    static string PrettySize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unit = 0;
        for (; size >= 1024 && unit < units.Length - 1; unit++)
            size /= 1024;

        return $"{Math.Round(size, 2).ToString(CultureInfo.InvariantCulture)} {units[unit]}";
    }

    // RFC 2397: data:<type>[;<parameter>=<value>]*;base64,<data>
    [GeneratedRegex(@"^data:([\w.+-]+/[\w.+-]+)(?:;[\w.+-]+=[^;,]*)*;base64,", RegexOptions.IgnoreCase)]
    private static partial Regex DataUriPrefix();
}
