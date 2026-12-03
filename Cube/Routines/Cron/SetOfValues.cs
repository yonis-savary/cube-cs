using System.Globalization;
using System.Text.RegularExpressions;

namespace Cube.Routines.Cron;

public sealed partial class SetOfValues(IReadOnlyList<int> values) : ICronValue
{
    public IReadOnlyList<int> HeldValues { get; } = values;

    public static bool Accepts(string value) => Pattern().IsMatch(value);

    public static ICronValue From(string value) => new SetOfValues([.. value.Split(',').Select(item => int.Parse(item, CultureInfo.InvariantCulture))]);

    public bool Matches(int value, int fieldMinimum) => HeldValues.Contains(value);

    [GeneratedRegex(@"^(\d+,)+\d+$")]
    private static partial Regex Pattern();
}
