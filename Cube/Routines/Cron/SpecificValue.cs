using System.Globalization;

namespace Cube.Routines.Cron;

public sealed class SpecificValue(int value) : ICronValue
{
    public int Value { get; } = value;

    public IReadOnlyList<int> HeldValues => [Value];

    public static bool Accepts(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);

    public static ICronValue From(string value) => new SpecificValue(int.Parse(value, CultureInfo.InvariantCulture));

    public bool Matches(int value, int fieldMinimum) => value == Value;
}
