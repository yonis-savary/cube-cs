namespace Cube.Routines.Cron;

public sealed class AnyValue : ICronValue
{
    public IReadOnlyList<int> HeldValues => [];

    public static bool Accepts(string value) => value == "*";

    public static ICronValue From(string value) => new AnyValue();

    public bool Matches(int value, int fieldMinimum) => true;
}
