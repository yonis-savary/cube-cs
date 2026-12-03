using Cube.Core;
using Cube.Env;
using Cube.Routines;
using Cube.Tests.Cli;

namespace Cube.Tests.Routines;

public sealed class ReportMailer
{
    public static int StaticRuns;

    public int Runs { get; private set; }

    public static void SendDaily() => Interlocked.Increment(ref StaticRuns);

    public async Task SendWeekly(Storage storage)
    {
        await Task.Yield();
        storage.Append("weekly.log", "sent\n");
        Runs++;
    }

    public static void Fail() => throw new InvalidOperationException("SMTP is down");

    internal static void Hidden() { }
}

public sealed class ReportSchedule : Schedule
{
    public override void Tasks(Scheduler scheduler) => scheduler
        .Add("0 7 * * *", ReportMailer.SendDaily)
        .Add(CronExpression.EveryDayOfTheWeek(), new ReportMailer().SendWeekly, locked: false);
}

public sealed class SchedulerTests : IDisposable
{
    readonly Storage storage = new(Directory.CreateTempSubdirectory("cube-scheduler-").FullName);

    public void Dispose() => Directory.Delete(storage.Root, true);

    [Fact]
    public void SchedulesAreDiscovered()
    {
        var tasks = new Scheduler().Tasks.Where(task => task.ClassName == typeof(ReportMailer).FullName).ToArray();

        Assert.Equal(["Cube.Tests.Routines.ReportMailer::SendDaily", "Cube.Tests.Routines.ReportMailer::SendWeekly"], tasks.Select(task => task.Name));
        Assert.Equal([true, false], tasks.Select(task => task.Locked));
    }

    [Fact]
    public void ALambdaCannotBeScheduled()
    {
        var exception = Assert.Throws<ArgumentException>(() => new Scheduler().Add("* * * * *", () => { }));
        Assert.Contains("not a lambda", exception.Message);
    }

    [Fact]
    public async Task LaunchRunsTheDueTasksOnly()
    {
        var started = new List<string>();

        await new Scheduler().Launch(new DateTime(2026, 12, 3, 7, 0, 0), task =>
        {
            lock (started)
                started.Add(task.Name);
            return Task.FromResult(0);
        });

        Assert.Contains("Cube.Tests.Routines.ReportMailer::SendDaily", started);
        Assert.DoesNotContain("Cube.Tests.Routines.ReportMailer::SendWeekly", started);
    }

    [Fact]
    public async Task RunInjectsTheDependenciesOfAnInstanceMethod()
    {
        var ran = await Storage.WithInstanceAsync(storage, () => new Scheduler().Run(Scheduler.FindTask(typeof(ReportMailer).FullName!, nameof(ReportMailer.SendWeekly))));

        Assert.True(ran);
        Assert.Equal("sent\n", storage.Read("weekly.log"));
    }

    [Fact]
    public async Task ALockedTaskIsSkippedWhileItsPreviousRunHoldsTheLock()
    {
        var lockPath = storage.Child("Scheduler").GetPath("Cube-Tests-Routines-ReportMailer--SendDaily.lock");
        var before = ReportMailer.StaticRuns;

        bool skipped;
        using (new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            skipped = !await new Scheduler().Run(typeof(ReportMailer).GetMethod(nameof(ReportMailer.SendDaily))!, storage: storage);

        var ranAfterwards = await new Scheduler().Run(typeof(ReportMailer).GetMethod(nameof(ReportMailer.SendDaily))!, storage: storage);

        Assert.True(skipped);
        Assert.True(ranAfterwards);
        Assert.Equal(before + 1, ReportMailer.StaticRuns);
    }

    [Theory]
    [InlineData("App.Missing", "Run", "no class is named [App.Missing]")]
    [InlineData("Cube.Tests.Routines.ReportMailer", "Hidden", "has no public Hidden() method")]
    public void FindTaskRefusesWhatCannotRun(string className, string methodName, string error) =>
        Assert.Contains(error, Assert.Throws<ArgumentException>(() => Scheduler.FindTask(className, methodName)).Message);

    [Fact]
    public void TheRunCommandRunsATaskAndReportsAFailure()
    {
        var before = ReportMailer.StaticRuns;

        var (status, failed, missing, error) = Storage.WithInstance(storage, () =>
        {
            var (status, _, _) = CommandLineTests.Run("routine:run", "Cube.Tests.Routines.ReportMailer", "SendDaily", "--without-lock");
            var (failed, _, _) = CommandLineTests.Run("routine:run", "Cube.Tests.Routines.ReportMailer", "Fail");
            var (missing, _, error) = CommandLineTests.Run("routine:run");
            return (status, failed, missing, error);
        });

        Assert.Equal((0, 1, 1), (status, failed, missing));
        Assert.Equal(before + 1, ReportMailer.StaticRuns);
        Assert.Contains("routine:run App.Reports SendWeekly", error);
    }

    [Fact]
    public void TheGenerateCommandPrintsACrontabLine()
    {
        var (status, output, _) = CommandLineTests.Run("routine:generate");

        Assert.Equal(0, status);
        Assert.Contains("* * * * * cd ", output);
        Assert.Contains("routine:launch", output);
    }
}
