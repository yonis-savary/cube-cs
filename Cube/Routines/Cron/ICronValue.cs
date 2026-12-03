namespace Cube.Routines.Cron;

public interface ICronValue
{
    static abstract bool Accepts(string value);

    static abstract ICronValue From(string value);

    IReadOnlyList<int> HeldValues { get; }

    bool Matches(int value, int fieldMinimum);
}
