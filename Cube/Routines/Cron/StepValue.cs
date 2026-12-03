using System.Globalization;
using System.Text.RegularExpressions;

namespace Cube.Routines.Cron;

public sealed partial class StepValue : ICronValue
{
    public StepValue(int step)
    {
        if (step < 1)
            throw new ArgumentException($"A cron step must be greater than zero, got */{step}");

        Step = step;
    }

    public int Step { get; }

    public IReadOnlyList<int> HeldValues => [Step];

    public static bool Accepts(string value) => Pattern().IsMatch(value);

    public static ICronValue From(string value) => new StepValue(int.Parse(value[2..], CultureInfo.InvariantCulture));

    public bool Matches(int value, int fieldMinimum) => (value - fieldMinimum) % Step == 0;

    [GeneratedRegex(@"^\*/\d+$")]
    private static partial Regex Pattern();
}
