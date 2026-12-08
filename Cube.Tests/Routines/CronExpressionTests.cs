using Cube.Routines;

namespace Cube.Tests.Routines;

public class CronExpressionTests
{
    [Theory]
    [InlineData("* * * * *", "2026-12-03 14:27", true)]
    [InlineData("27 14 * * *", "2026-12-03 14:27", true)]
    [InlineData("28 14 * * *", "2026-12-03 14:27", false)]
    [InlineData("*/15 * * * *", "2026-12-03 14:45", true)]
    [InlineData("*/15 * * * *", "2026-12-03 14:46", false)]
    [InlineData("0 9-17 * * *", "2026-12-03 17:00", true)]
    [InlineData("0 9-17 * * *", "2026-12-03 18:00", false)]
    [InlineData("0 0 1,15 * *", "2026-12-15 00:00", true)]
    [InlineData("0 0 */2 * *", "2026-12-03 00:00", true)]
    [InlineData("0 0 */2 * *", "2026-12-04 00:00", false)]
    [InlineData("0 0 * */3 *", "2026-10-01 00:00", true)]
    [InlineData("0 0 * * 0", "2026-12-06 00:00", true)]
    [InlineData("0 0 * * 7", "2026-12-06 00:00", true)]
    [InlineData("0 0 * * 1", "2026-12-06 00:00", false)]
    [InlineData("0 0 13 * 5", "2026-12-04 00:00", true)]
    [InlineData("0 0 13 * 5", "2026-12-13 00:00", true)]
    [InlineData("0 0 13 * 5", "2026-12-14 00:00", false)]
    [InlineData("0 0 13 * *", "2026-12-04 00:00", false)]
    public void MatchesAMoment(string expression, string moment, bool matches) =>
        Assert.Equal(matches, new CronExpression(expression).Matches(DateTime.Parse(moment, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("* * * *", "five fields")]
    [InlineData("*  * * * *", "five fields")]
    [InlineData("60 * * * *", "minute field")]
    [InlineData("* 24 * * *", "hour field")]
    [InlineData("* * 0 * *", "day of the month field")]
    [InlineData("* * * 13 *", "month field")]
    [InlineData("* * * * 8", "day of the week field")]
    [InlineData("0-2000000000 * * * *", "minute field")]
    [InlineData("* 0-2147483647 * * *", "hour field")]
    [InlineData("5-1 * * * *", "maximum greater")]
    [InlineData("*/0 * * * *", "greater than zero")]
    [InlineData("MON * * * *", "is not a cron field value")]
    public void RefusesAnInvalidExpression(string expression, string error) =>
        Assert.Contains(error, Assert.Throws<ArgumentException>(() => new CronExpression(expression)).Message);

    [Fact]
    public void BuildsTheCommonExpressions()
    {
        Assert.Equal("*/5 * * * *", CronExpression.EveryMinute(5).ToString());
        Assert.Equal("0 * * * *", CronExpression.EveryHour().ToString());
        Assert.Equal("0 0 */2 * *", CronExpression.EveryDayOfTheMonth(2).ToString());
        Assert.Equal("0 0 * * *", CronExpression.EveryDayOfTheWeek().ToString());
    }
}
