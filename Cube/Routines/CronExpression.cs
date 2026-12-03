using System.Reflection;
using Cube.Core;
using Cube.Routines.Cron;

namespace Cube.Routines;

public sealed class CronExpression
{
    static readonly Lazy<IReadOnlyList<Type>> ValueTypes = new(() => [.. Autoloader.ClassesThatImplements(typeof(ICronValue)).Where(type => !type.IsAbstract)]);

    public CronExpression(string expression)
    {
        var fields = expression.Split(' ');
        if (fields.Length != 5 || fields.Any(field => field == ""))
            throw new ArgumentException($"[{expression}] is not a cron expression: five fields separated by one space are expected (minute hour day-of-month month day-of-week)");

        Expression = expression;
        Minute = Bounded(fields[0], 0, 59, "minute");
        Hour = Bounded(fields[1], 0, 23, "hour");
        DayOfTheMonth = Bounded(fields[2], 1, 31, "day of the month");
        Month = Bounded(fields[3], 1, 12, "month");
        DayOfTheWeek = Bounded(fields[4], 0, 7, "day of the week");
    }

    public string Expression { get; }

    public ICronValue Minute { get; }

    public ICronValue Hour { get; }

    public ICronValue DayOfTheMonth { get; }

    public ICronValue Month { get; }

    public ICronValue DayOfTheWeek { get; }

    public static CronExpression EveryMinute(int step = 1) => new($"{Every(step)} * * * *");

    public static CronExpression EveryHour(int step = 1) => new($"0 {Every(step)} * * *");

    public static CronExpression EveryDayOfTheMonth(int step = 1) => new($"0 0 {Every(step)} * *");

    public static CronExpression EveryDayOfTheWeek(int step = 1) => new($"0 0 * * {Every(step)}");

    public bool Matches(DateTime moment) =>
        Minute.Matches(moment.Minute, 0)
        && Hour.Matches(moment.Hour, 0)
        && Month.Matches(moment.Month, 1)
        && MatchesDay(moment);

    public override string ToString() => Expression;

    // crontab(5): when both day fields are restricted, a day matching either of them is enough
    bool MatchesDay(DateTime moment)
    {
        var matchesDayOfTheMonth = DayOfTheMonth.Matches(moment.Day, 1);
        var matchesDayOfTheWeek = MatchesDayOfTheWeek((int)moment.DayOfWeek);

        var eitherIsAny = DayOfTheMonth is AnyValue || DayOfTheWeek is AnyValue;
        return eitherIsAny
            ? matchesDayOfTheMonth && matchesDayOfTheWeek
            : matchesDayOfTheMonth || matchesDayOfTheWeek;
    }

    // 7 is the other name cron gives to sunday
    bool MatchesDayOfTheWeek(int dayOfTheWeek) =>
        DayOfTheWeek.Matches(dayOfTheWeek, 0) || (dayOfTheWeek == 0 && DayOfTheWeek.Matches(7, 0));

    static string Every(int step) => step == 1 ? "*" : $"*/{step}";

    static ICronValue Bounded(string field, int min, int max, string label)
    {
        var value = Parse(field);
        if (value.HeldValues.Any(held => held < min || held > max))
            throw new ArgumentException($"The {label} field of a cron expression must hold values between {min} and {max}, got [{field}]");

        return value;
    }

    static ICronValue Parse(string field)
    {
        foreach (var type in ValueTypes.Value)
        {
            if ((bool)Invoke(type, nameof(ICronValue.Accepts), field))
                return (ICronValue)Invoke(type, nameof(ICronValue.From), field);
        }

        throw new ArgumentException($"[{field}] is not a cron field value, tried [{string.Join(", ", ValueTypes.Value.Select(type => type.Name))}]");
    }

    static object Invoke(Type type, string method, string field) =>
        type.GetMethod(method, BindingFlags.Public | BindingFlags.Static, [typeof(string)])!.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [field], null)!;
}
