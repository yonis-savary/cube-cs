using Cube.Web.Http.Rules;

namespace Cube.Tests.Web.Http.Rules;

public class ParamTests
{
    static object? Valid(Rule rule, object? value)
    {
        var result = rule.Validate(value, "field");
        Assert.True(result.IsValid, string.Join(", ", result.Messages));
        return result.Result;
    }

    static string Error(Rule rule, object? value)
    {
        var result = rule.Validate(value, "field");
        Assert.False(result.IsValid);
        return Assert.Single(result.Messages);
    }

    [Theory]
    [InlineData(12L, 12L)]
    [InlineData(12, 12L)]
    [InlineData("12", 12L)]
    [InlineData("-5", -5L)]
    public void IntegerAcceptsWholeNumbers(object value, long expected)
    {
        Assert.Equal(expected, Valid(Param.Integer(), value));
    }

    [Theory]
    [InlineData("1.9")]
    [InlineData(" 5")]
    [InlineData("abc")]
    [InlineData(1.5)]
    [InlineData("99999999999999999999")]
    public void IntegerRefusesAnythingElse(object value)
    {
        Assert.StartsWith("field must be an integer", Error(Param.Integer(), value));
    }

    [Theory]
    [InlineData("1.5", 1.5)]
    [InlineData(2L, 2.0)]
    [InlineData("1e3", 1000.0)]
    public void FloatAcceptsNumbersAndNumericStrings(object value, double expected)
    {
        Assert.Equal(expected, Valid(Param.Float(), value));
    }

    [Fact]
    public void FloatRefusesNonNumbers()
    {
        Assert.Equal("field must be a float", Error(Param.Float(), "abc"));
        Assert.Equal("field must be a float", Error(Param.Float(), "NaN"));
    }

    [Fact]
    public void StringTrimsAndConvertsScalars()
    {
        Assert.Equal("Ada", Valid(Param.String(), "  Ada "));
        Assert.Equal("  Ada ", Valid(Param.String(trim: false), "  Ada "));
        Assert.Equal("12", Valid(Param.String(), 12L));
        Assert.Equal("true", Valid(Param.String(), true));
        Assert.StartsWith("field must be a string", Error(Param.String(), new List<object?> { 1L }));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData("on", true)]
    [InlineData("YES", true)]
    [InlineData("1", true)]
    [InlineData(1L, true)]
    [InlineData("no", false)]
    [InlineData("off", false)]
    [InlineData("FALSE", false)]
    [InlineData("0", false)]
    [InlineData(0L, false)]
    public void BooleanReadsTruthyAndFalsyWords(object value, bool expected)
    {
        Assert.Equal(expected, Valid(Param.Boolean(), value));
    }

    [Theory]
    [InlineData("banana")]
    [InlineData("")]
    [InlineData(2L)]
    public void BooleanRefusesOtherValues(object value)
    {
        Assert.StartsWith("field must be a boolean", Error(Param.Boolean(), value));
    }

    [Fact]
    public void TypedRulesReadTheNullWordAsNull()
    {
        Assert.Null(Valid(Param.Integer(nullable: true), "null"));
        Assert.Null(Valid(Param.Float(nullable: true), "NULL"));
        Assert.Null(Valid(Param.Boolean(nullable: true), "null"));
        Assert.Null(Valid(Param.Date(nullable: true), "null"));
        Assert.Equal("field cannot be null", Error(Param.Integer(), "null"));
        Assert.Equal("null", Valid(Param.String(nullable: true), "null"));
    }

    [Fact]
    public void AnUrlIsAtMost2048CharactersLong()
    {
        var path = "https://example.org/";

        Assert.Equal(2048, ((string)Valid(Param.Url(), path + new string('a', 2048 - path.Length))!).Length);
        Assert.False(Param.Url().Validate(path + new string('a', 2049 - path.Length), "field").IsValid);
        Assert.False(Param.Url().Validate(new string(':', 4 * 1024 * 1024), "field").IsValid);
    }

    [Fact]
    public void AnErrorNeverRepeatsTheValue()
    {
        const string secret = "hunter2-is-my-password";
        Rule[] rules = [Param.Integer(), Param.Email(), Param.Uuid(), Param.Date(), Param.Url(), Param.String().InArray("draft")];

        foreach (var rule in rules)
            Assert.DoesNotContain(secret, Error(rule, secret));
    }

    [Fact]
    public void FormatsAreChecked()
    {
        Assert.Equal("ada@example.org", Valid(Param.Email(), "ada@example.org"));
        Assert.Equal("field must be an email", Error(Param.Email(), "bad"));
        Assert.Equal("example.org/path?x=1", Valid(Param.Url(), "example.org/path?x=1"));
        Assert.Equal("https://example.org", Valid(Param.Url(), "https://example.org"));
        Assert.StartsWith("field must be an URL", Error(Param.Url(), "not a url"));
        Assert.StartsWith("field must be an URL (http, https)", Error(Param.Url(), "javascript://example.com/%0Aalert(1)"));
        Assert.StartsWith("field must be an URL", Error(Param.Url(), "javascript:document.cookie"));
        Assert.Equal("ftp://files.example.org/catalog.pdf", Valid(Param.Url(schemes: ["ftp"]), "ftp://files.example.org/catalog.pdf"));
        Assert.StartsWith("field must be an URL (ftp)", Error(Param.Url(schemes: ["ftp"]), "https://example.org"));
        Assert.Equal("0B8E4C39-1F7B-4A8E-9C61-1D9E2A1F0B3C", Valid(Param.Uuid(), "0B8E4C39-1F7B-4A8E-9C61-1D9E2A1F0B3C"));
        Assert.StartsWith("field must be an UUID", Error(Param.Uuid(), "1234"));
    }

    [Fact]
    public void DateNeedsAnExistingDay()
    {
        Assert.Equal("2024-02-29", Valid(Param.Date(), "2024-02-29"));
        Assert.StartsWith("field must be a Date", Error(Param.Date(), "2023-02-29"));
        Assert.StartsWith("field must be a Date", Error(Param.Date(), "29/02/2024"));
    }

    [Fact]
    public void DatetimeAcceptsBothFormats()
    {
        Assert.Equal("2026-11-27 14:30:00", Valid(Param.Datetime(), "2026-11-27 14:30:00"));
        Assert.Equal("2026-11-27T14:30:00+01:00", Valid(Param.Datetime(), "2026-11-27T14:30:00+01:00"));
        Assert.Equal("2026-11-27 00:00:00", Valid(Param.Datetime(addTimeIfMissing: true), "2026-11-27"));
        Assert.StartsWith("field must be a datetime", Error(Param.Datetime(), "2026-11-27 24:00:00"));
        Assert.StartsWith("field must be a datetime", Error(Param.Datetime(), "2026-11-27"));
    }

    [Fact]
    public void NullIsRefusedUnlessNullable()
    {
        Assert.Equal("field cannot be null", Error(Param.String(), null));
        Assert.Null(Valid(Param.String(nullable: true), null));
        Assert.Null(Valid(Param.Integer().Nullable(), null));
    }

    [Fact]
    public void DefaultReplacesNull()
    {
        Assert.Equal("customer", Valid(Param.String().Default("customer"), null));
        Assert.True(Param.String().Default("customer").HasDefault);
    }

    [Fact]
    public void InArrayAndIsBetweenRefine()
    {
        Assert.Equal("draft", Valid(Param.String().InArray("draft", "published"), "draft"));
        Assert.Equal("field must be in values draft,published", Error(Param.String().InArray("draft", "published"), "gone"));
        Assert.Equal(5L, Valid(Param.Integer().IsBetween(1, 100), "5"));
        Assert.Equal(100L, Valid(Param.Integer().IsBetween(1, 100), 100L));
        Assert.Equal("field must be between 1 and 100 (cannot be equal)", Error(Param.Integer().IsBetween(1, 100, canBeEqual: false), 100L));
        Assert.Equal(new object[] { "draft", "published" }, Param.String().InArray("draft", "published").Metadata[Rule.MetaEnum]);
    }

    [Fact]
    public void CustomStepsRunInOrderAndStopAtTheFirstFailure()
    {
        var seen = new List<object?>();
        var rule = Param.Integer()
            .WithCondition(value => (long)value! % 2 == 0, "{key} must be even, got {value}")
            .WithTransformer(value =>
            {
                seen.Add(value);
                return (long)value! * 10;
            });

        Assert.Equal(40L, Valid(rule, "4"));
        Assert.Equal("field must be even, got 3", Error(rule, "3"));
        Assert.Equal([4L], seen);
        Assert.Equal("field must be an integer", Error(rule, "x"));
    }

    [Fact]
    public void ValueConditionLetsNullThrough()
    {
        var rule = Param.String(nullable: true).WithValueCondition(value => ((string)value!).Length > 2, value => $"too short: {value}");

        Assert.Null(Valid(rule, null));
        Assert.Equal("too short: ab", Error(rule, "ab"));
    }

    [Fact]
    public void ErrorMessagesDefaultTheKeyToValue()
    {
        Assert.Equal(["value cannot be null"], Param.String().Validate(null).Messages);
    }
}
