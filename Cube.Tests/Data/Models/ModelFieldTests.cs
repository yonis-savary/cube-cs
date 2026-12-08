using Cube.Data.Models;

namespace Cube.Tests.Data.Models;

public sealed class ModelFieldTests
{
    [Theory]
    [InlineData("12.50", "12.50")]
    [InlineData(12.5, "12.5")]
    [InlineData(" -3 ", "-3")]
    public void ADecimalRuleAcceptsNumbersAndNumericStrings(object given, string validated)
    {
        var result = ModelField.Decimal("price", 10, 2).ToRule().Validate(given, "price");

        Assert.True(result.IsValid);
        Assert.Equal(validated, result.Result);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1e5")]
    [InlineData("99999999999999999999999999999999")]
    public void ADecimalRuleRefusesWhatIsNotADecimal(string given)
    {
        var result = ModelField.Decimal("price", 10, 2).ToRule().Validate(given, "price");

        Assert.False(result.IsValid);
    }

    [Fact]
    public void ARequestWithAnInvalidDecimalIsAValidationError()
    {
        var result = Product.ToObjectParam().Validate(new Dictionary<string, object?> { ["name"] = "Desk", ["price"] = "abc" });

        Assert.False(result.IsValid);
        Assert.True(result.Children.ContainsKey("price"));
    }
}
