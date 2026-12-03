using System.Reflection;

namespace Cube.Routines;

public sealed class ScheduledTask(CronExpression cron, MethodInfo method, bool locked)
{
    public CronExpression Cron { get; } = cron;

    public MethodInfo Method { get; } = method;

    public bool Locked { get; } = locked;

    public string ClassName => Method.DeclaringType!.FullName!;

    public string MethodName => Method.Name;

    public string Name => $"{ClassName}::{MethodName}";
}
