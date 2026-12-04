using System.Diagnostics;
using System.Reflection;
using Cube.Core;
using Cube.Data;
using Cube.Env;
using Cube.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Routines;

[Shared]
public sealed class Scheduler : Component<Scheduler>
{
    readonly List<ScheduledTask> tasks = [];
    readonly Lock loadLock = new();
    bool schedulesAreLoaded;

    public IReadOnlyList<ScheduledTask> Tasks
    {
        get
        {
            LoadSchedules();
            return tasks;
        }
    }

    public void LoadSchedules(Injector? injector = null)
    {
        injector ??= Injector.Instance;
        lock (loadLock)
        {
            if (schedulesAreLoaded)
                return;
            schedulesAreLoaded = true;

            foreach (var scheduleType in Autoloader.ClassesThatExtends<Schedule>())
                ((Schedule)injector.Instanciate(scheduleType)).Tasks(this);
        }
    }

    public Scheduler Add(string cron, Delegate task, bool locked = true) => Add(new CronExpression(cron), task, locked);

    public Scheduler Add(CronExpression cron, Delegate task, bool locked = true)
    {
        tasks.Add(new ScheduledTask(cron, AssertIsTask(task.Method), locked));
        return this;
    }

    public static MethodInfo FindTask(string className, string methodName)
    {
        var type = Autoloader.Classes.FirstOrDefault(candidate => candidate.FullName == className)
            ?? throw new ArgumentException($"Cannot run task [{className}::{methodName}]: no class is named [{className}]");

        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).FirstOrDefault(candidate => candidate.Name == methodName)
            ?? throw new ArgumentException($"Cannot run task [{className}::{methodName}]: [{className}] has no public {methodName}() method");

        return AssertIsTask(method);
    }

    public async Task Launch(DateTime? now = null, Func<ScheduledTask, Task<int>>? runner = null, Logger? logger = null)
    {
        now ??= DateTimeConfiguration.Resolve().Now().DateTime;
        runner ??= RunInChildProcess;
        logger ??= Logger.Instance;

        var due = Tasks.Where(task => task.Cron.Matches(now.Value)).ToArray();
        var exitCodes = await Task.WhenAll(due.Select(runner));

        foreach (var (task, exitCode) in due.Zip(exitCodes))
        {
            if (exitCode != 0)
                logger.LogError("Task {Task} exited with code {Code}", task.Name, exitCode);
        }
    }

    public async Task<bool> Run(MethodInfo task, bool locked = true, Storage? storage = null, Injector? injector = null, Logger? logger = null)
    {
        storage ??= Storage.Instance;
        logger ??= Logger.Instance;
        AssertIsTask(task);

        if (!locked)
        {
            await Call(task, injector);
            return true;
        }

        var name = $"{task.DeclaringType!.FullName}::{task.Name}";
        var lockPath = storage.Child("Scheduler").GetPath($"{string.Concat(name.Select(character => char.IsAsciiLetterOrDigit(character) ? character : '-'))}.lock");

        // The system releases a FileShare.None handle when its process dies, as flock() does
        FileStream lockFile;
        try
        {
            lockFile = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            logger.LogWarning("Skipped {Task}, its previous run is still running", name);
            return false;
        }

        await using (lockFile)
            await Call(task, injector);

        return true;
    }

    static async Task Call(MethodInfo task, Injector? injector)
    {
        injector ??= Injector.Instance;
        var target = task.IsStatic ? null : injector.Instanciate(task.DeclaringType!);
        var result = task.Invoke(target, BindingFlags.DoNotWrapExceptions, null, injector.GetDependencies(task, [], task.DeclaringType), null);

        if (result is Task pending)
            await pending;
    }

    static MethodInfo AssertIsTask(MethodInfo method)
    {
        var isNamedMethod = method.DeclaringType is { } type && !type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false) && !method.Name.Contains('<');
        if (!isNamedMethod)
            throw new ArgumentException($"Cannot schedule [{method.Name}]: a scheduled task is a public method of a class, which routine:run finds by name, not a lambda");
        if (!method.IsPublic)
            throw new ArgumentException($"Cannot schedule [{method.DeclaringType!.FullName}::{method.Name}]: the method must be public");

        return method;
    }

    static async Task<int> RunInChildProcess(ScheduledTask task)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };

        // Run as "dotnet App.dll", the application is the first argument of the dotnet host
        var isDotnetHost = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet";
        if (isDotnetHost)
            start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);

        foreach (var argument in new[] { "routine:run", task.ClassName, task.MethodName })
            start.ArgumentList.Add(argument);
        if (!task.Locked)
            start.ArgumentList.Add("--without-lock");

        using var process = Process.Start(start)!;
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}
