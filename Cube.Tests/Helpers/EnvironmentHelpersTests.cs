using Cube.Env;
using Cube.Helpers;
using static Cube.Helpers.EnvironmentHelpers;

namespace Cube.Tests.Helpers;

public class EnvironmentHelpersTests
{
    static T With<T>(Func<T> callback, params (string Key, string Value)[] values)
    {
        var environment = new AppEnvironment();
        foreach (var (key, value) in values)
            environment.Set(key, value);

        return AppEnvironment.WithInstance(environment, callback);
    }

    [Fact]
    public void EnvReadsTheAmbientEnvironment()
    {
        Assert.Equal("value", With(() => EnvironmentHelpers.Env("CUBE_TEST_HELPER"), ("CUBE_TEST_HELPER", "value")));
        Assert.Equal("fallback", With(() => EnvironmentHelpers.Env("CUBE_TEST_UNKNOWN", "fallback")));
    }

    [Theory]
    [InlineData("prod", true)]
    [InlineData("production", true)]
    [InlineData("staging", false)]
    [InlineData("dev", false)]
    public void IsProductionChecksTheEnvironmentName(string name, bool expected)
    {
        Assert.Equal(expected, With(IsProduction, ("env", name)));
    }

    [Theory]
    [InlineData("dev", true)]
    [InlineData("local", true)]
    [InlineData("testing", true)]
    [InlineData("staging", false)]
    [InlineData("preprod", false)]
    public void IsDebugOnlyAcceptsDevelopmentNames(string name, bool expected)
    {
        Assert.Equal(expected, With(IsDebug, ("env", name)));
    }

    [Fact]
    public void EnvironmentFallsBackToTheEnvironmentKey()
    {
        Assert.Equal("prod", With(EnvironmentName, ("environment", "prod")));
    }

    [Fact]
    public void AppKeyRequiresThirtyTwoBytes()
    {
        var key = new string('k', 32);

        Assert.Equal(key, AppKey(key));
        Assert.Contains("31 bytes", Assert.Throws<InvalidOperationException>(() => AppKey(new string('k', 31))).Message);
        Assert.Throws<InvalidOperationException>(() => With(() => AppKey()));
    }
}
