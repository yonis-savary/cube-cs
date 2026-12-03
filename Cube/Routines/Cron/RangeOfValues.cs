using System.Globalization;
using System.Text.RegularExpressions;

namespace Cube.Routines.Cron;

public sealed partial class RangeOfValues : ICronValue
{
    public RangeOfValues(int min, int max)
    {
        if (min > max)
            throw new ArgumentException($"A cron range needs its maximum greater than or equal to its minimum, got {min}-{max}");

        Min = min;
        Max = max;
    }

    public int Min { get; }

    public int Max { get; }

    public IReadOnlyList<int> HeldValues => [.. Enumerable.Range(Min, Max - Min + 1)];

    public static bool Accepts(string value) => Pattern().IsMatch(value);

    public static ICronValue From(string value)
    {
        var bounds = value.Split('-').Select(bound => int.Parse(bound, CultureInfo.InvariantCulture)).ToArray();
        return new RangeOfValues(bounds[0], bounds[1]);
    }

    public bool Matches(int value, int fieldMinimum) => Min <= value && value <= Max;

    [GeneratedRegex(@"^\d+-\d+$")]
    private static partial Regex Pattern();
}
