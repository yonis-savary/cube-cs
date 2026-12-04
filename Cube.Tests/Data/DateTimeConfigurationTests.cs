using System.Text.Json;
using Cube.Data;
using Cube.Env.Configuration;
using Cube.Tests.Data.Models;
using Cube.Web.Http;

namespace Cube.Tests.Data;

public sealed class DateTimeConfigurationTests
{
    static readonly Configuration Paris = new(new DateTimeConfiguration("Europe/Paris"));

    [Fact]
    public void WithoutTimezoneTheApplicationWorksInUtc()
    {
        Assert.Equal(TimeZoneInfo.Utc, new DateTimeConfiguration().TimeZone);
        Assert.Equal(TimeSpan.Zero, new DateTimeConfiguration().Now().Offset);
    }

    [Fact]
    public void AnUnknownTimezoneIsRefused()
    {
        var exception = Assert.Throws<ArgumentException>(() => new DateTimeConfiguration("Europe/Lyon"));
        Assert.Contains("got [Europe/Lyon]", exception.Message);
    }

    [Fact]
    public void NowIsInTheApplicationTimezone()
    {
        var tokyo = new DateTimeConfiguration("Asia/Tokyo");

        Assert.Equal(TimeSpan.FromHours(9), tokyo.Now().Offset);
    }

    [Fact]
    public void ATimeWithoutOffsetIsInTheApplicationTimezone()
    {
        var product = Configuration.WithInstance(Paris, () => new Product { CreatedAt = new DateTime(2026, 12, 1, 10, 0, 0) });

        Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), product.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, product.CreatedAt!.Value.Kind);
    }

    [Theory]
    [InlineData("2026-12-01 10:00:00", "2026-12-01T09:00:00Z")]
    [InlineData("2026-07-01 10:00:00", "2026-07-01T08:00:00Z")]
    [InlineData("2026-12-01T10:00:00Z", "2026-12-01T10:00:00Z")]
    [InlineData("2026-12-01T10:00:00+05:00", "2026-12-01T05:00:00Z")]
    [InlineData("2026-03-29 02:30:00", "2026-03-29T01:30:00Z")]
    public void AStringIsReadWithItsOffsetOrInTheApplicationTimezone(string given, string expected)
    {
        var product = Configuration.WithInstance(Paris, () => Product.FromDictionary(new Dictionary<string, object?> { ["created_at"] = given }));

        Assert.Equal(DateTime.Parse(expected, null, System.Globalization.DateTimeStyles.AdjustToUniversal), product.CreatedAt);
    }

    [Fact]
    public void AStoredTimeIsReadAsUtcWhateverTheApplicationTimezone()
    {
        var stored = Configuration.WithInstance(Paris, () => Product.Fields["created_at"].FromStorage("2026-12-01 09:00:00"));

        Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), stored);
    }

    [Fact]
    public void AModelAnswersItsTimesInTheApplicationTimezone()
    {
        var json = Configuration.WithInstance(Paris, () =>
            Response.Json(new Product { Name = "Desk", CreatedAt = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc) }).Body!);

        Assert.Equal("2026-12-01T10:00:00+01:00", JsonDocument.Parse(json).RootElement.GetProperty("created_at").GetString());
    }

    [Fact]
    public void TheOutputFormatAppliesToModelsAndToTheDatesOfAResponse()
    {
        var configuration = new Configuration(new DateTimeConfiguration("Europe/Paris", "dd/MM/yyyy HH:mm"));
        var moment = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        var json = Configuration.WithInstance(configuration, () => Response.Json(new
        {
            product = new Product { Name = "Desk", CreatedAt = moment },
            sent_at = moment,
            read_at = new DateTimeOffset(moment),
        }).Body!);

        var root = JsonDocument.Parse(json).RootElement;
        Assert.Equal("01/12/2026 10:00", root.GetProperty("product").GetProperty("created_at").GetString());
        Assert.Equal("01/12/2026 10:00", root.GetProperty("sent_at").GetString());
        Assert.Equal("01/12/2026 10:00", root.GetProperty("read_at").GetString());
    }

    [Theory]
    [InlineData(DateTimeConfiguration.Rfc3339Format, true)]
    [InlineData("o", true)]
    [InlineData("yyyy-MM-dd HH:mm:ss", false)]
    public void KnowsWhetherItsOutputFormatIsRfc3339(string format, bool isRfc3339)
    {
        Assert.Equal(isRfc3339, new DateTimeConfiguration(outputFormat: format).IsRfc3339);
    }
}
