using System.Text.Json;
using Cube.Web.Http.Rules;

namespace Cube.Tests.Web.Http.Rules;

public class CompositeParamTests
{
    static Dictionary<string, object?> Object(params (string Key, object? Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value);

    static ObjectParam ProductRule() => Param.Object(new()
    {
        ["name"] = Param.String(),
        ["price_dollar"] = Param.Float(nullable: true).Optional(),
        ["managers"] = Param.Array(Param.Object(new() { ["email"] = Param.Email() })),
    });

    [Fact]
    public void ObjectValidatesEachKeyAndLeavesUnknownKeysOut()
    {
        var result = ProductRule().Validate(Object(
            ("name", " Lamp "),
            ("managers", new List<object?> { Object(("email", "ada@example.org")) }),
            ("unknown", "dropped")));

        Assert.True(result.IsValid);
        var validated = Assert.IsType<Dictionary<string, object?>>(result.Result);
        Assert.Equal(["name", "managers"], validated.Keys);
        Assert.Equal("Lamp", validated["name"]);
    }

    [Fact]
    public void ErrorsAreKeyedLikeTheInput()
    {
        var result = ProductRule().Validate(Object(
            ("name", null),
            ("price_dollar", "abc"),
            ("managers", new List<object?> { Object(("email", "ada@example.org")), Object(("email", "bad")) })));

        Assert.Equal(
            """{"name":["name cannot be null"],"price_dollar":["price_dollar must be a float, got abc"],"managers":{"1":{"email":["email must be an email, got bad"]}}}""",
            JsonSerializer.Serialize(result.ToErrors()));
    }

    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, true, false, true)]
    public void RequiredOptionalAndNullableAreSeparate(bool nullable, bool optional, bool missingRefused, bool nullAccepted)
    {
        var rule = Param.Object(new() { ["name"] = Param.String(nullable: nullable).Optional(optional) });

        Assert.Equal(missingRefused, !rule.Validate(Object()).IsValid);
        Assert.Equal(nullAccepted, rule.Validate(Object(("name", null))).IsValid);
    }

    [Fact]
    public void MissingKeyMessagesAndOptionalKeysLeftOut()
    {
        var rule = Param.Object(new() { ["name"] = Param.String(), ["note"] = Param.String().Optional() });

        Assert.Equal(["name is required"], rule.Validate(Object()).Children["name"].Messages);
        Assert.Equal(["name"], ((Dictionary<string, object?>)rule.Validate(Object(("name", "x"))).Result!).Keys);
    }

    [Fact]
    public void DefaultFillsAMissingKey()
    {
        var rule = Param.Object(new() { ["role"] = Param.String().Default("customer") });

        Assert.Equal("customer", ((Dictionary<string, object?>)rule.Validate(Object()).Result!)["role"]);
    }

    [Fact]
    public void ObjectRefusesOtherShapesAndReadsNullAsEmpty()
    {
        Assert.Equal(["request must be an object, got [1]"], ProductRule().Validate(new List<object?> { 1L }, "request").Messages);
        Assert.True(ProductRule().Validate(null).Children.ContainsKey("name"));
        Assert.Null(Param.Object(nullable: true).Validate(null).Result);
    }

    [Fact]
    public void ObjectKeysCanBeChanged()
    {
        var rule = ProductRule().Without("managers").WithOptionalKeys("name").With(new() { ["sku"] = Param.String() });

        Assert.Equal(["name", "price_dollar", "sku"], rule.Rules.Keys);
        Assert.True(rule.Rules["name"].IsOptional);
        Assert.False(rule.WithRequiredKeys("name").Rules["name"].IsOptional);
    }

    [Fact]
    public void ObjectConditionsSeeTheValidatedChildren()
    {
        var rule = Param.Object(new() { ["password"] = Param.String(), ["confirmation"] = Param.String() })
            .WithCondition(value => value is Dictionary<string, object?> values && Equals(values["password"], values["confirmation"]), "passwords do not match");

        Assert.True(rule.Validate(Object(("password", " secret"), ("confirmation", "secret "))).IsValid);
        Assert.Equal(["passwords do not match"], rule.Validate(Object(("password", "a"), ("confirmation", "b"))).Messages);
    }

    [Fact]
    public void ArrayValidatesEveryItemAndItsSize()
    {
        var rule = Param.Array(Param.Integer()).MaxSize(2);

        Assert.Equal(new List<object?> { 1L, 2L }, rule.Validate(new List<object?> { "1", 2L }).Result);
        Assert.Equal(["tags must be an array with a maximum of 2 items"], rule.Validate(new List<object?> { 1L, 2L, 3L }, "tags").Messages);
        Assert.Equal(["tags.1 must be an integer, got x"], rule.Validate(new List<object?> { 1L, "x" }, "tags").Children["1"].Messages);
        Assert.Equal(["tags must be a list, got abc"], rule.Validate("abc", "tags").Messages);
        Assert.Equal(["tags cannot be null"], rule.Validate(null, "tags").Messages);
        Assert.True(Param.Array(Param.Integer(), nullable: true).Validate(null).IsValid);
        Assert.False(Param.Array(Param.Integer()).MinSize(1).Validate(new List<object?>()).IsValid);
        Assert.False(Param.Array(Param.Integer()).Size(2).Validate(new List<object?> { 1L }).IsValid);
    }

    [Fact]
    public void AnyKeyObjectChecksEveryValue()
    {
        var rule = Param.AnyKeyObject(Param.Integer());

        Assert.Equal(Object(("fr", 1L), ("en", 2L)), rule.Validate(Object(("fr", "1"), ("en", 2L))).Result);
        Assert.Equal(["en must be an integer, got x"], rule.Validate(Object(("fr", 1L), ("en", "x"))).Children["en"].Messages);
    }

    [Fact]
    public void AnyParamKeepsTheValue()
    {
        var value = Object(("anything", 1L));

        Assert.Same(value, new AnyParam().Validate(value).Result);
    }
}
