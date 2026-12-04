using System.Globalization;
using Cube.Env.Configuration;

namespace Cube.Data;

public sealed class DateTimeConfiguration(string? timezone = null, string outputFormat = DateTimeConfiguration.Rfc3339Format)
    : ConfigurationElement<DateTimeConfiguration>
{
    public const string Rfc3339Format = "yyyy-MM-dd'T'HH:mm:sszzz";

    static readonly string[] Rfc3339Formats = [Rfc3339Format, "yyyy-MM-dd'T'HH:mm:ss.fffzzz", "o", "O"];

    public TimeZoneInfo TimeZone { get; } = timezone is null ? TimeZoneInfo.Utc : FindTimeZone(timezone);

    public string OutputFormat { get; } = outputFormat;

    public bool IsRfc3339 => Rfc3339Formats.Contains(OutputFormat);

    public DateTimeOffset Now() => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZone);

    public DateTimeOffset ToApplicationTime(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, TimeZone);

    public DateTimeOffset ToApplicationTime(DateTime moment) => ToApplicationTime(new DateTimeOffset(ToUniversalTime(moment, TimeZoneInfo.Utc)));

    public DateTime ToUniversalTime(DateTime moment) => ToUniversalTime(moment, TimeZone);

    public string Format(DateTimeOffset moment) => ToApplicationTime(moment).ToString(OutputFormat, CultureInfo.InvariantCulture);

    public string Format(DateTime moment) => ToApplicationTime(moment).ToString(OutputFormat, CultureInfo.InvariantCulture);

    // GetUtcOffset() answers the standard offset for a time a daylight saving change skips, so 02:30 becomes 03:30 as in PHP, where ConvertTimeToUtc() would throw
    public static DateTime ToUniversalTime(DateTime moment, TimeZoneInfo zoneOfUnqualifiedTimes) => moment.Kind switch
    {
        DateTimeKind.Utc => moment,
        DateTimeKind.Local => moment.ToUniversalTime(),
        _ => DateTime.SpecifyKind(moment - zoneOfUnqualifiedTimes.GetUtcOffset(moment), DateTimeKind.Utc),
    };

    static TimeZoneInfo FindTimeZone(string timezone)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timezone);
        }
        catch (TimeZoneNotFoundException exception)
        {
            throw new ArgumentException($"DateTimeConfiguration timezone must be a timezone identifier such as [Europe/Paris], got [{timezone}]", nameof(timezone), exception);
        }
    }
}
