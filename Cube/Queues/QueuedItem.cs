namespace Cube.Queues;

public sealed record QueuedItem(string Payload, int Attempt, DateTimeOffset AvailableAt)
{
    public static QueuedItem Now(string payload) => new(payload, 1, DateTimeOffset.UtcNow);

    public static QueuedItem In(TimeSpan delay, string payload) => new(payload, 1, DateTimeOffset.UtcNow + delay);

    public QueuedItem ToNextAttempt(TimeSpan delay) => new(Payload, Attempt + 1, DateTimeOffset.UtcNow + delay);

    public bool IsDue(DateTimeOffset? now = null) => AvailableAt <= (now ?? DateTimeOffset.UtcNow);
}
