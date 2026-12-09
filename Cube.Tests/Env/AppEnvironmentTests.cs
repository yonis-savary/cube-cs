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
    [InlineData("true")]
    [InlineData("On")]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("none")]
    public void WordsAreKeptAsWritten(string written)
    {
        Assert.Equal(written, FromLines($"FLAG={written}").Get("FLAG"));
    }

    [Fact]
    public void TheProcessEnvironmentWinsOverTheFile()
    {
        Environment.SetEnvironmentVariable("CUBE_TEST_OVERRIDDEN", "from process");

        Assert.Equal("from process", FromLines("CUBE_TEST_OVERRIDDEN=from file").Get("CUBE_TEST_OVERRIDDEN"));
    }

    [Fact]
    public void TheExportPrefixIsIgnored()
    {
        var environment = FromLines("export DB_HOST=db.local", "export\tDB_PORT=3306");

        Assert.Equal("db.local", environment.Get("DB_HOST"));
        Assert.Equal("3306", environment.Get("DB_PORT"));
    }

    [Fact]
    public void ACommentEndsAnUnquotedValueAfterASpace()
    {
        var environment = FromLines("DB_HOST=db.local # the primary", "HOME_URL=http://shop.test/#top", "EMPTY= # nothing", "QUOTED=\"a # b\" # a comment");

        Assert.Equal("db.local", environment.Get("DB_HOST"));
        Assert.Equal("http://shop.test/#top", environment.Get("HOME_URL"));
        Assert.Equal("", environment.Get("EMPTY"));
        Assert.Equal("a # b", environment.Get("QUOTED"));
    }

    [Fact]
    public void DoubleQuotesReadEscapesAndSingleQuotesDoNot()
    {
        var environment = FromLines(@"DOUBLE=""line\nnext \""quoted\"" back\\slash""", @"SINGLE='line\nnext'");

        Assert.Equal("line\nnext \"quoted\" back\\slash", environment.Get("DOUBLE"));
        Assert.Equal(@"line\nnext", environment.Get("SINGLE"));
    }

    [Fact]
    public void AQuotedValueSpansSeveralLines()
    {
        var environment = FromLines("JWT_KEY=\"-----BEGIN PRIVATE KEY-----", "MIIEvQIBADANBgkqhkiG9w0BAQEFAASC", "-----END PRIVATE KEY-----\"", "NEXT=1");

        Assert.Equal("-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC\n-----END PRIVATE KEY-----", environment.Get("JWT_KEY"));
        Assert.Equal("1", environment.Get("NEXT"));
    }

    [Fact]
    public void WindowsLineEndingsAreRead()
    {
        File.WriteAllText(file, "DB_HOST=db.local\r\nDB_PORT=3306\r\n");

        Assert.Equal("db.local", new AppEnvironment(file).Get("DB_HOST"));
        Assert.Equal("3306", new AppEnvironment(file).Get("DB_PORT"));
    }

    [Fact]
    public void TextAfterAClosingQuoteIsRefused()
    {
        var exception = Assert.Throws<FormatException>(() => FromLines("VALID=1", "NAME=\"My\" shop"));

        Assert.Contains("line 2", exception.Message);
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
    public void AnUnclosedQuoteIsReportedWithoutItsValue()
    {
        var exception = Assert.Throws<FormatException>(() => FromLines("VALID=1", "JWT_KEY=\"-----BEGIN PRIVATE KEY-----", "MIIEvQIBADANBgkqhkiG9w0BAQEFAASC"));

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
