using Cube.Env;

namespace Cube.Tests.Env;

public sealed class AppEnvironmentTests : IDisposable
{
    readonly string file = Path.GetTempFileName();

    public void Dispose() => File.Delete(file);

    AppEnvironment FromLines(params string[] lines)
    {
        File.WriteAllLines(file, lines);
        return new AppEnvironment(file);
    }

    [Fact]
    public void ProcessEnvironmentVariablesAreRead()
    {
        Environment.SetEnvironmentVariable("CUBE_TEST_PROCESS_VARIABLE", "from process");

        Assert.Equal("from process", new AppEnvironment().Get("CUBE_TEST_PROCESS_VARIABLE"));
    }

    [Fact]
    public void FileValuesAreReadAndCommentsSkipped()
    {
        var environment = FromLines("# a comment", "", "DB_HOST = db.local", "DB_PORT=3306");

        Assert.Equal("db.local", environment.Get("DB_HOST"));
        Assert.Equal("3306", environment.Get("DB_PORT"));
    }

    [Fact]
    public void QuotesAreRemovedAndKeepTheValueLiteral()
    {
        var environment = FromLines("NAME=\"My shop\"", "SINGLE='x = y'", "LITERAL=\"true\"");

        Assert.Equal("My shop", environment.Get("NAME"));
        Assert.Equal("x = y", environment.Get("SINGLE"));
        Assert.Equal("true", environment.Get("LITERAL"));
    }

    [Theory]
    [InlineData("true", "1")]
    [InlineData("On", "1")]
    [InlineData("yes", "1")]
    [InlineData("false", "")]
    [InlineData("off", "")]
    [InlineData("none", "")]
    [InlineData("null", "")]
    public void KeywordsAreConvertedLikeCubePhpDoes(string written, string read)
    {
        Assert.Equal(read, FromLines($"FLAG={written}").Get("FLAG"));
    }

    [Fact]
    public void TheFileOverridesTheProcessEnvironment()
    {
        Environment.SetEnvironmentVariable("CUBE_TEST_OVERRIDDEN", "from process");

        Assert.Equal("from file", FromLines("CUBE_TEST_OVERRIDDEN=from file").Get("CUBE_TEST_OVERRIDDEN"));
    }

    [Fact]
    public void AMissingFileIsIgnored()
    {
        Assert.Equal("fallback", new AppEnvironment("/does/not/exist/.env").Get("ANYTHING", "fallback"));
    }

    [Fact]
    public void AnInvalidLineIsReportedWithItsNumber()
    {
        var exception = Assert.Throws<FormatException>(() => FromLines("VALID=1", "not a pair"));

        Assert.Contains("line 2", exception.Message);
    }

    [Fact]
    public void AnInvalidLineIsNotCopiedIntoTheMessage()
    {
        var exception = Assert.Throws<FormatException>(() => FromLines("JWT_KEY=\"-----BEGIN PRIVATE KEY-----", "MIIEvQIBADANBgkqhkiG9w0BAQEFAASC"));

        Assert.Contains("line 2", exception.Message);
        Assert.DoesNotContain("MIIEvQIBADANBgkqhkiG9w0BAQEFAASC", exception.Message);
    }

    [Fact]
    public void SetOverridesAValue()
    {
        var environment = new AppEnvironment();

        environment.Set("CUBE_TEST_SET", "set");

        Assert.Equal("set", environment.Get("CUBE_TEST_SET"));
    }
}
