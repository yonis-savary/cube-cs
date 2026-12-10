namespace Cube.Web.Http;

public sealed record ByteRange(long Offset, long Length)
{
    public static readonly ByteRange Unsatisfiable = new(0, 0);

    public bool IsSatisfiable => Length > 0;

    public long Last => Offset + Length - 1;

    // RFC 9110 §14.1.2, one range only: null tells the caller to ignore the header and send the whole file
    public static ByteRange? Parse(string header, long size)
    {
        var separator = header.IndexOf('=');
        if (separator < 0 || !header[..separator].Trim().Equals("bytes", StringComparison.OrdinalIgnoreCase))
            return null;

        var spec = header[(separator + 1)..].Trim();
        if (spec.Contains(',') || spec.IndexOf('-') is not (var dash and >= 0))
            return null;

        var first = spec[..dash].Trim();
        var last = spec[(dash + 1)..].Trim();
        if (first == "")
            return Suffix(last, size);
        if (Position(first) is not { } offset || (last != "" && Position(last) is null))
            return null;

        var end = last == "" ? long.MaxValue : Position(last)!.Value;
        if (end < offset)
            return null;
        if (offset >= size)
            return Unsatisfiable;

        return new ByteRange(offset, Math.Min(end, size - 1) - offset + 1);
    }

    static ByteRange? Suffix(string length, long size)
    {
        if (Position(length) is not { } suffix)
            return null;

        return suffix == 0 || size == 0 ? Unsatisfiable : new ByteRange(size - Math.Min(suffix, size), Math.Min(suffix, size));
    }

    // Digits only; a number too large for a long still means "past the end of any file"
    static long? Position(string value)
    {
        if (value == "" || !value.All(char.IsAsciiDigit))
            return null;

        return long.TryParse(value, out var position) ? position : long.MaxValue;
    }
}
