using System.Text.Json.Nodes;
using Cube.Cli;
using Cube.Cli.Commands.Make;
using Cube.Data;
using Cube.Data.Models;
using Cube.Data.Models.Relations;
using Cube.Env.Configuration;
using Cube.Tests.Data.Models;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Cube.Web.OpenApi;
using Cube.Web.OpenApi.Attributes;
using Cube.Web.OpenApi.Security;
using Cube.Web.Routing;

namespace Cube.Tests.Web.OpenApi;

public sealed class StoreProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["name"] = Param.String(),
        ["price"] = Param.Float(nullable: true).Optional(),
    });
}

public sealed class ProductSearchRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["query"] = Param.String(),
        ["page"] = Param.Integer().Optional(),
    });
}

public sealed class ImportProductsRequest : Request
{
    public override Rule GetRules() => Param.Object(new() { ["names"] = Param.Array(Param.String()) });

    public override ObjectParam GetQueryRules() => Param.Object(new()
    {
        ["agency_id"] = Param.Integer(),
        ["dry_run"] = Param.Boolean().Optional(),
    });
}

[OptionalKeys("label")]
[NullableKeys("agency", "created_at")]
public sealed class CatalogProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new
    {
        id = product.Id,
        label = product.Name,
        agency = product.Agency.Load()?.Name,
        created_at = product.CreatedAt,
    };
}

public sealed class PricedProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new
    {
        id = product.Id,
        name = product.Name,
        price = product.Price,
        agency = product.Agency.IsLoaded ? new { name = product.Agency.Value?.Name, city = product.Agency.Value?.City } : null,
    };
}

public sealed class StrictPriceProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new { id = product.Id, price = product.Price!.Value };
}

[NullableKeys("agency.city")]
public sealed class AgencyCityProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new { id = product.Id, agency = product.Agency.IsLoaded ? new { city = "Lyon" } : null };
}

[MapKeys("labels")]
public sealed class TranslatedProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new { id = product.Id, labels = new Dictionary<string, string> { ["fr"] = product.Name } };
}

[NullableKeys("country")]
public sealed class MisdeclaredProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new { id = product.Id };
}

public sealed class ProductReview : Model<ProductReview>, IModelDescriptor
{
    public static string Table => "product_review";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.Integer("rating").NotNull(),
        ModelField.Integer("product_id").NotNull().References<Product>("id"));

    public HasOne<Product> Product => HasOne<Product>("product", "product_id", "id");
}

public sealed record ProductStock(int Quantity, string? Warehouse, DateOnly CountedOn);

[RawResponse(Status = StatusCode.Unauthorized, Description = "Not logged in", Json = """{"error":"unauthorized"}""")]
public class CatalogEndpoints
{
    [Endpoint("Show a product")]
    public Product? Show(Request request, Product product) => product;

    public void Destroy(Request request, Product product)
    {
    }

    public IReadOnlyList<Product> Search(ProductSearchRequest request) => [];

    [Endpoint("Store a product", OperationId = "storeProduct")]
    [ModelResponse(typeof(Product), Status = StatusCode.Created, With = ["agency"])]
    public Response Store(StoreProductRequest request) => Response.Created();

    [ModelResponse(typeof(ProductReview), IsArray = true, With = ["product.agency.products"])]
    public Response Reviews(Request request) => new();

    [ResourceResponse(typeof(CatalogProductResource))]
    public Response Present(Request request, int id) => new();

    [ResourceResponse(typeof(CatalogProductResource), Key = "product", Json = """{"token":"tok_abcdef","expires_at":"2026-12-04T10:00:00+01:00"}""", Status = StatusCode.Created)]
    public Response Publish(Request request) => new();

    [ResourceResponse(typeof(CatalogProductResource), IsArray = true, Key = "products")]
    public Response Featured(Request request) => new();

    [RawResponse(Status = StatusCode.Unauthorized, Description = "Token expired", Json = """{"error":"expired"}""")]
    public ProductStock Stock(Request request, string code) => new(0, null, DateOnly.MinValue);

    [RawResponse(Json = """{"scores": {"alice": {"points": 3, "badge": "gold"}}, "meta": {"page": 1, "cursor": "c_42"}}""", MapKeys = ["scores"], NullableKeys = ["scores.*.badge", "meta.cursor"], OptionalKeys = ["meta.cursor"])]
    public Response Leaderboard(Request request) => new();

    [ResourceResponse(typeof(CatalogProductResource), Key = "product", Json = """{"secret": "whsec_abcdef", "tags": {"color": "red"}}""", NullableKeys = ["secret"], MapKeys = ["tags"])]
    public Response Reveal(Request request) => new();

    [ResourceResponse(typeof(CatalogProductResource), Key = "product", Json = """{"token": "tok_abcdef"}""", Status = StatusCode.Created)]
    [ResourceResponse(typeof(TranslatedProductResource), Key = "related", IsArray = true, Status = StatusCode.Created)]
    public Response Duplicate(Request request) => new();

    public void ImportNames(ImportProductsRequest request)
    {
    }

    [QueryParameter("format", typeof(string), Description = "csv or json")]
    [QueryParameter("limit", typeof(int), Required = true)]
    public Response Export(Request request) => new();

    [RawBody("text/csv")]
    [QueryParameter("agency_id", typeof(long), Required = true)]
    public void ImportCsv(Request request)
    {
    }

    [RawBody("text/csv")]
    public void Import(Request request)
    {
    }

    [Hidden]
    public void Internal(Request request)
    {
    }
}

public sealed class OpenApiGeneratorTests
{
    readonly CatalogEndpoints endpoints = new();

    static JsonObject Generate(IEnumerable<Route> routes, List<string>? log = null, IOpenApiSecurityScheme? scheme = null) =>
        new OpenApiGenerator(new OpenApiConfiguration(Path.Combine(Path.GetTempPath(), "openapi.json"), "Catalog", "1.2.0", scheme)).Generate(routes, line => log?.Add(line));

    [Fact]
    public void DescribesARouteReceivingAModelSlug()
    {
        var document = Generate([Route.Get("/products/{int:product}", endpoints.Show)]);

        var operation = document["paths"]!["/products/{product}"]!["get"]!;
        Assert.Equal("3.1.0", document["openapi"]!.GetValue<string>());
        Assert.Equal("Catalog", document["info"]!["title"]!.GetValue<string>());
        Assert.Equal("showAProduct", operation["operationId"]!.GetValue<string>());
        Assert.Equal("integer", operation["parameters"]![0]!["schema"]!["type"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/Product", operation["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>());
        Assert.Equal("No content", operation["responses"]!["204"]!["description"]!.GetValue<string>());
        Assert.Equal("No item matches the given slug", operation["responses"]!["404"]!["description"]!.GetValue<string>());
        Assert.Equal("Not logged in", operation["responses"]!["401"]!["description"]!.GetValue<string>());
    }

    [Fact]
    public void AGetRouteIsNotDescribedAsAHeadOperation()
    {
        var path = Generate([Route.Get("/products/{int:product}", endpoints.Show)])["paths"]!["/products/{product}"]!.AsObject();

        Assert.Equal(["get"], path.Select(operation => operation.Key));
    }

    [Fact]
    public void DescribesEveryModelItReaches()
    {
        var schemas = Generate([Route.Get("/products/{product}", endpoints.Show)])["components"]!["schemas"]!;

        var product = schemas["Product"]!;
        Assert.Equal(new[] { "string", "null" }, product["properties"]!["price"]!["type"]!.AsArray().Select(type => type!.GetValue<string>()));
        Assert.Equal("#/components/schemas/Agency", product["properties"]!["agency"]!["oneOf"]![0]!["$ref"]!.GetValue<string>());
        Assert.Equal("array", schemas["Agency"]!["properties"]!["products"]!["type"]!.GetValue<string>());
        Assert.NotNull(product["example"]!["name"]);
        Assert.Equal(product["example"]!.ToJsonString(), Generate([Route.Get("/products/{product}", endpoints.Show)])["components"]!["schemas"]!["Product"]!["example"]!.ToJsonString());
    }

    [Fact]
    public void AModelTimeIsADateTimeOnlyWhenTheOutputFormatIsRfc3339()
    {
        var routes = new[] { Route.Get("/products/{product}", endpoints.Show) };
        var custom = new Configuration(new DateTimeConfiguration(outputFormat: "dd/MM/yyyy HH:mm"));

        var rfc3339 = Generate(routes)["components"]!["schemas"]!["Product"]!["properties"]!["created_at"]!;
        var other = Configuration.WithInstance(custom, () => Generate(routes))["components"]!["schemas"]!["Product"]!["properties"]!["created_at"]!;

        Assert.Contains("date-time", rfc3339.ToJsonString());
        Assert.DoesNotContain("date-time", other.ToJsonString());
    }

    [Fact]
    public void AnUntypedSlugTakesTheSchemaOfItsParameter()
    {
        var parameters = Generate([Route.Get("/products/{product}", endpoints.Show), Route.Get("/stocks/{code}", endpoints.Stock)])["paths"]!;

        Assert.Equal("integer", parameters["/products/{product}"]!["get"]!["parameters"]![0]!["schema"]!["type"]!.GetValue<string>());
        Assert.Equal("string", parameters["/stocks/{code}"]!["get"]!["parameters"]![0]!["schema"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void AVoidMethodAnswersNoContent()
    {
        var responses = Generate([Route.Delete("/products/{product}", endpoints.Destroy)])["paths"]!["/products/{product}"]!["delete"]!["responses"]!;

        Assert.Equal("No content", responses["204"]!["description"]!.GetValue<string>());
        Assert.Null(responses["200"]);
    }

    [Fact]
    public void ABodyRouteDescribesItsRulesAndTheirErrors()
    {
        var document = Generate([Route.Post("/products", endpoints.Store)]);

        var operation = document["paths"]!["/products"]!["post"]!;
        var body = operation["requestBody"]!["content"]!["application/json"]!["schema"]!;
        Assert.Equal("storeProduct", operation["operationId"]!.GetValue<string>());
        Assert.Null(operation["parameters"]);
        Assert.Equal(new[] { "name" }, body["required"]!.AsArray().Select(key => key!.GetValue<string>()));
        Assert.Equal(new[] { "number", "null" }, body["properties"]!["price"]!["type"]!.AsArray().Select(type => type!.GetValue<string>()));
        Assert.Equal("#/components/schemas/ValidationErrors", operation["responses"]!["422"]!["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>());
        Assert.NotNull(document["components"]!["schemas"]!["ValidationErrors"]!["anyOf"]);
    }

    [Fact]
    public void AModelResponseCanCarryItsLoadedRelations()
    {
        var created = Generate([Route.Post("/products", endpoints.Store)])["paths"]!["/products"]!["post"]!["responses"]!["201"]!["content"]!["application/json"]!["schema"]!;

        Assert.Equal("#/components/schemas/Product", created["allOf"]![0]!["$ref"]!.GetValue<string>());
        Assert.Equal("agency", created["allOf"]![1]!["required"]![0]!.GetValue<string>());
        Assert.Equal("#/components/schemas/Agency", created["allOf"]![1]!["properties"]!["agency"]!["oneOf"]![0]!["$ref"]!.GetValue<string>());
    }

    [Fact]
    public void ALoadedRelationIsTypedAtEveryLevel()
    {
        var reviews = Generate([Route.Get("/reviews", endpoints.Reviews)])["paths"]!["/reviews"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        var review = reviews["items"]!["allOf"]![1]!;
        var product = review["properties"]!["product"]!;
        Assert.Equal("#/components/schemas/ProductReview", reviews["items"]!["allOf"]![0]!["$ref"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/Product", product["allOf"]![0]!["$ref"]!.GetValue<string>());

        var agency = product["allOf"]![1]!["properties"]!["agency"]!;
        Assert.Equal("null", agency["oneOf"]![1]!["type"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/Agency", agency["oneOf"]![0]!["allOf"]![0]!["$ref"]!.GetValue<string>());
        Assert.Equal("""{"type":"array","items":{"$ref":"#/components/schemas/Product"}}""", agency["oneOf"]![0]!["allOf"]![1]!["properties"]!["products"]!.ToJsonString());
    }

    [Fact]
    public void ARelationWhoseKeyIsRequiredIsNeverNull()
    {
        var schemas = Generate([Route.Get("/reviews", endpoints.Reviews)])["components"]!["schemas"]!;

        Assert.Equal("#/components/schemas/Product", schemas["ProductReview"]!["properties"]!["product"]!["$ref"]!.GetValue<string>());
        Assert.NotNull(schemas["Product"]!["properties"]!["agency"]!["oneOf"]);
    }

    [Fact]
    public void AReadRouteGivesItsRulesAsQueryParameters()
    {
        var operation = Generate([Route.Get("/products", endpoints.Search)])["paths"]!["/products"]!["get"]!;

        var parameters = operation["parameters"]!.AsArray();
        Assert.Equal(new[] { "query", "page" }, parameters.Select(parameter => parameter!["name"]!.GetValue<string>()));
        Assert.Equal(new[] { true, false }, parameters.Select(parameter => parameter!["required"]!.GetValue<bool>()));
        Assert.Null(operation["requestBody"]);
        Assert.Equal("array", operation["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void AResourceResponseIsDescribedFromItsExample()
    {
        var content = Generate([Route.Get("/catalog/{id}", endpoints.Present)])["paths"]!["/catalog/{id}"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!;

        var schema = content["schema"]!;
        Assert.Equal(new[] { "id", "agency", "created_at" }, schema["required"]!.AsArray().Select(key => key!.GetValue<string>()));
        Assert.Equal("string", schema["properties"]!["label"]!["type"]!.GetValue<string>());
        Assert.Null(schema["properties"]!["label"]!["format"]);
        Assert.Equal("""{"type":["string","null"],"format":"date-time"}""", schema["properties"]!["created_at"]!.ToJsonString());
        Assert.NotNull(content["example"]!["label"]);
    }

    [Fact]
    public void AResourceResponseCanSitUnderAKeyBesideOtherValues()
    {
        var content = Generate([Route.Post("/catalog/publish", endpoints.Publish)])["paths"]!["/catalog/publish"]!["post"]!["responses"]!["201"]!["content"]!["application/json"]!;

        var schema = content["schema"]!;
        Assert.Equal(new[] { "product", "token", "expires_at" }, schema["required"]!.AsArray().Select(key => key!.GetValue<string>()));
        Assert.Equal(new[] { "id", "agency", "created_at" }, schema["properties"]!["product"]!["required"]!.AsArray().Select(key => key!.GetValue<string>()));
        Assert.Equal("""{"type":["string","null"],"format":"date-time"}""", schema["properties"]!["product"]!["properties"]!["created_at"]!.ToJsonString());
        Assert.Equal("""{"type":"string"}""", schema["properties"]!["token"]!.ToJsonString());
        Assert.Equal("date-time", schema["properties"]!["expires_at"]!["format"]!.GetValue<string>());
        Assert.Equal("tok_abcdef", content["example"]!["token"]!.GetValue<string>());
        Assert.NotNull(content["example"]!["product"]!["id"]);
    }

    [Fact]
    public void AResourceListCanSitUnderAKey()
    {
        var schema = Generate([Route.Get("/catalog/featured", endpoints.Featured)])["paths"]!["/catalog/featured"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        Assert.Equal("array", schema["properties"]!["products"]!["type"]!.GetValue<string>());
        Assert.Equal(new[] { "products" }, schema["required"]!.AsArray().Select(key => key!.GetValue<string>()));
    }

    [Theory]
    [InlineData(null, """{"token":"x"}""", "no Key")]
    [InlineData("product", """["x"]""", "must be an object")]
    [InlineData("product", """{"product":1}""", "already holds the key [product]")]
    public void AMisplacedResourceKeyStopsTheGeneration(string? key, string json, string message)
    {
        var attribute = new ResourceResponseAttribute(typeof(CatalogProductResource)) { Key = key, Json = json };

        var exception = Assert.Throws<InvalidOperationException>(() => attribute.Describe(new SchemaBuilder()));

        Assert.Contains(message, exception.Message);
    }

    [Fact]
    public void AResourceKeyFedByANullableColumnIsNullable()
    {
        var (schema, _) = new SchemaBuilder().Resource(typeof(PricedProductResource), ["agency"]);

        var properties = schema["properties"]!;
        Assert.Equal("""["number","null"]""", properties["price"]!["type"]!.ToJsonString());
        Assert.Equal("string", properties["name"]!["type"]!.GetValue<string>());
        Assert.Equal("""["string","null"]""", properties["agency"]!["properties"]!["city"]!["type"]!.ToJsonString());
        Assert.Equal("string", properties["agency"]!["properties"]!["name"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void AResourceReadingANullableColumnAsSetKeepsItsDeclaredTypes()
    {
        var (schema, _) = new SchemaBuilder().Resource(typeof(StrictPriceProductResource), []);

        Assert.Equal("number", schema["properties"]!["price"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void AKeyDeclaredUnderARelationNotLoadedIsIgnored()
    {
        var (unloaded, _) = new SchemaBuilder().Resource(typeof(AgencyCityProductResource), []);
        var (loaded, _) = new SchemaBuilder().Resource(typeof(AgencyCityProductResource), ["agency"]);

        Assert.NotNull(unloaded["properties"]!["agency"]);
        Assert.Equal("""["string","null"]""", loaded["properties"]!["agency"]!["properties"]!["city"]!["type"]!.ToJsonString());
    }

    [Fact]
    public void AResourceCannotDeclareAKeyItDoesNotAnswer()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new SchemaBuilder().Resource(typeof(MisdeclaredProductResource), []));

        Assert.Contains("country", exception.Message);
    }

    [Fact]
    public void AJsonExampleDeclaresItsMapsNullableAndOptionalKeys()
    {
        var schema = Generate([Route.Get("/leaderboard", endpoints.Leaderboard)])["paths"]!["/leaderboard"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        var scores = schema["properties"]!["scores"]!;
        Assert.Null(scores["properties"]);
        Assert.Equal("""{"type":"object","properties":{"points":{"type":"integer"},"badge":{"type":["string","null"]}},"required":["points","badge"]}""", scores["additionalProperties"]!.ToJsonString());
        Assert.Equal("""["page"]""", schema["properties"]!["meta"]!["required"]!.ToJsonString());
        Assert.Equal("""["string","null"]""", schema["properties"]!["meta"]!["properties"]!["cursor"]!["type"]!.ToJsonString());
        Assert.Equal("""["scores","meta"]""", schema["required"]!.ToJsonString());
    }

    [Fact]
    public void TheJsonBesideAResourceDeclaresItsKeys()
    {
        var schema = Generate([Route.Get("/reveal", endpoints.Reveal)])["paths"]!["/reveal"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        Assert.Equal("""["product","secret","tags"]""", schema["required"]!.ToJsonString());
        Assert.Equal("""["string","null"]""", schema["properties"]!["secret"]!["type"]!.ToJsonString());
        Assert.Equal("""{"type":"string"}""", schema["properties"]!["tags"]!["additionalProperties"]!.ToJsonString());
    }

    [Fact]
    public void AResourceDeclaresItsMaps()
    {
        var (schema, _) = new SchemaBuilder().Resource(typeof(TranslatedProductResource), []);

        Assert.Equal("""{"type":"object","additionalProperties":{"type":"string"}}""", schema["properties"]!["labels"]!.ToJsonString());
    }

    [Theory]
    [InlineData("""{"name": "Lyon"}""", "country", "declares the key [country]")]
    [InlineData("""{"name": "Lyon"}""", "name", "declares [name] as a map")]
    public void AMapKeyMustBeAnObjectOfTheExample(string json, string mapKey, string message)
    {
        var attribute = new RawResponseAttribute { Json = json, MapKeys = [mapKey] };

        var exception = Assert.Throws<InvalidOperationException>(() => attribute.Describe(new SchemaBuilder()));

        Assert.Contains(message, exception.Message);
    }

    [Fact]
    public void ResourcesOfTheSameStatusSitTogetherUnderTheirKeys()
    {
        var content = Generate([Route.Post("/products/{id}/duplicate", endpoints.Duplicate)])["paths"]!["/products/{id}/duplicate"]!["post"]!["responses"]!["201"]!["content"]!["application/json"]!;

        Assert.Equal("""["product","token","related"]""", content["schema"]!["required"]!.ToJsonString());
        Assert.Equal("array", content["schema"]!["properties"]!["related"]!["type"]!.GetValue<string>());
        Assert.Equal("tok_abcdef", content["example"]!["token"]!.GetValue<string>());
        Assert.NotNull(content["example"]!["related"]![0]!["labels"]);
    }

    [Fact]
    public void ResponsesSharingAStatusMustBeResourcesUnderDifferentKeys()
    {
        var unkeyed = new ResourceResponseAttribute(typeof(CatalogProductResource));
        var sameKey = new ResourceResponseAttribute(typeof(TranslatedProductResource)) { Key = "product" };
        var keyed = new ResourceResponseAttribute(typeof(CatalogProductResource)) { Key = "product" };

        Assert.Contains("has no Key", Assert.Throws<InvalidOperationException>(() => ResourceResponseAttribute.DescribeTogether([keyed, unkeyed], new SchemaBuilder())).Message);
        Assert.Contains("describe the key [product]", Assert.Throws<InvalidOperationException>(() => ResourceResponseAttribute.DescribeTogether([keyed, sameKey], new SchemaBuilder())).Message);
    }

    [Fact]
    public void QueryRulesAreQueryParametersOfABodyRoute()
    {
        var operation = Generate([Route.Post("/products/import", endpoints.ImportNames)])["paths"]!["/products/import"]!["post"]!;

        var parameters = operation["parameters"]!.AsArray();
        Assert.Equal(new[] { "agency_id", "dry_run" }, parameters.Select(parameter => parameter!["name"]!.GetValue<string>()));
        Assert.Equal(new[] { "query", "query" }, parameters.Select(parameter => parameter!["in"]!.GetValue<string>()));
        Assert.Equal(new[] { true, false }, parameters.Select(parameter => parameter!["required"]!.GetValue<bool>()));
        Assert.NotNull(operation["requestBody"]!["content"]!["application/json"]!["schema"]!["properties"]!["names"]);
    }

    [Fact]
    public void ARouteDeclaresItsQueryParametersWithoutARequestClass()
    {
        var document = Generate([Route.Get("/products/export", endpoints.Export), Route.Post("/products/import.csv", endpoints.ImportCsv)]);

        var export = document["paths"]!["/products/export"]!["get"]!["parameters"]!.AsArray();
        Assert.Equal("""{"name":"format","in":"query","required":false,"schema":{"type":"string"},"description":"csv or json"}""", export[0]!.ToJsonString());
        Assert.Equal("""{"name":"limit","in":"query","required":true,"schema":{"type":"integer"}}""", export[1]!.ToJsonString());
        var import = document["paths"]!["/products/import.csv"]!["post"]!;
        Assert.Equal("agency_id", import["parameters"]![0]!["name"]!.GetValue<string>());
        Assert.NotNull(import["requestBody"]!["content"]!["text/csv"]);
    }

    [Fact]
    public void ARecordIsDescribedByReflection()
    {
        var schema = Generate([Route.Get("/stocks/{code}", endpoints.Stock)])["paths"]!["/stocks/{code}"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        Assert.Equal(new[] { "Quantity", "CountedOn" }, schema["required"]!.AsArray().Select(key => key!.GetValue<string>()));
        Assert.Equal(new[] { "string", "null" }, schema["properties"]!["Warehouse"]!["type"]!.AsArray().Select(type => type!.GetValue<string>()));
        Assert.Equal("date", schema["properties"]!["CountedOn"]!["format"]!.GetValue<string>());
    }

    [Fact]
    public void AMethodResponseReplacesTheOneItsClassDeclares()
    {
        var responses = Generate([Route.Get("/stocks/{code}", endpoints.Stock)])["paths"]!["/stocks/{code}"]!["get"]!["responses"]!;

        Assert.Equal("Token expired", responses["401"]!["description"]!.GetValue<string>());
    }

    [Fact]
    public void ARawBodyIsBinary()
    {
        var body = Generate([Route.Post("/imports", endpoints.Import)])["paths"]!["/imports"]!["post"]!["requestBody"]!;

        Assert.Equal("binary", body["content"]!["text/csv"]!["schema"]!["format"]!.GetValue<string>());
    }

    [Fact]
    public void IgnoresWhatItCannotDocument()
    {
        var log = new List<string>();
        var document = Generate(
        [
            Route.Get("/internal", endpoints.Internal),
            Route.Get("/ping", (Request request) => "pong"),
            Route.Any("/stocks/{code}", endpoints.Stock),
            Route.File("/robots.txt", "robots.txt"),
        ], log);

        Assert.Empty(document["paths"]!.AsObject());
        Assert.Contains("Ignored hidden route: /internal", log);
        Assert.Contains("Ignored lambda (without [Endpoint]) route: /ping", log);
        Assert.Contains(log, line => line.StartsWith("Ignored any-method", StringComparison.Ordinal));
        Assert.Contains("Ignored hidden route: /robots.txt", log);
    }

    [Fact]
    public void RefusesTwoOperationsWithTheSameId()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Generate([Route.Get("/products/{product}", endpoints.Show), Route.Get("/items/{product}", endpoints.Show)]));

        Assert.Contains("showAProduct", exception.Message);
    }

    [Fact]
    public void TellsApartTheOperationsOfAMethodServingSeveralHttpMethods()
    {
        var paths = Generate(
        [
            Route.Get("/featured", endpoints.Featured),
            Route.Post("/featured", endpoints.Featured),
            new Route("/import", endpoints.Import, ["GET", "PUT"]),
            Route.Post("/products", endpoints.Store),
        ])["paths"]!;

        Assert.Equal("featuredGet", paths["/featured"]!["get"]!["operationId"]!.GetValue<string>());
        Assert.Equal("featuredPost", paths["/featured"]!["post"]!["operationId"]!.GetValue<string>());
        Assert.Equal("importGet", paths["/import"]!["get"]!["operationId"]!.GetValue<string>());
        Assert.Equal("importPut", paths["/import"]!["put"]!["operationId"]!.GetValue<string>());
        Assert.Equal("storeProduct", paths["/products"]!["post"]!["operationId"]!.GetValue<string>());
    }

    [Fact]
    public void DeclaresItsSecurityScheme()
    {
        var document = Generate([Route.Get("/products/{product}", endpoints.Show)], scheme: new BearerToken());

        Assert.Equal("bearer", document["components"]!["securitySchemes"]!["BearerAuth"]!["scheme"]!.GetValue<string>());
        Assert.NotNull(document["security"]![0]!["BearerAuth"]);
    }

    [Fact]
    public void MakeOpenapiWritesTheConfiguredFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"cube-openapi-{Guid.NewGuid():N}", "openapi.json");
        var router = new Router(new RouterConfiguration(loadControllers: false));
        router.AddRoutes(Route.Get("/products/{product}", endpoints.Show));

        try
        {
            Assert.Equal(0, new Openapi(new OpenApiConfiguration(file), router).Execute(new Args()));
            Assert.NotNull(JsonNode.Parse(File.ReadAllText(file))!["paths"]!["/products/{product}"]);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
    }
}
