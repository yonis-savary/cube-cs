using System.Text.Json.Nodes;
using Cube.Cli;
using Cube.Data.Dtos;
using Cube.Data.Dtos.Types;

namespace Cube.Tests.Data.Dtos;

public sealed class OpenApiSourceTests : IDisposable
{
    const string PetStore = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Pet store", "version": "1.0.0" },
          "servers": [{ "url": "https://{tenant}.pets.example/v1", "variables": { "tenant": { "default": "demo" } } }],
          "security": [{ "apiKey": [] }],
          "paths": {
            "/pets": {
              "get": {
                "operationId": "listPets",
                "parameters": [
                  { "name": "limit", "in": "query", "required": false, "schema": { "type": "integer" } },
                  { "name": "tags", "in": "query", "explode": false, "schema": { "type": "array", "items": { "type": "string" } } }
                ],
                "responses": { "200": { "content": { "application/json": { "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } } } } } }
              },
              "post": {
                "operationId": "createPet",
                "requestBody": { "required": true, "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } } } },
                "responses": { "201": { "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } } } } }
              }
            },
            "/pets/{petId}": {
              "parameters": [{ "name": "petId", "in": "path", "required": true, "schema": { "type": "integer" } }],
              "get": {
                "operationId": "showPetById",
                "responses": { "200": { "content": { "application/json": { "schema": {
                  "type": "object", "required": ["pet"], "properties": { "pet": { "$ref": "#/components/schemas/Pet" }, "owner": { "type": "object", "properties": { "name": { "type": "string" } } } }
                } } } } }
              },
              "delete": {
                "operationId": "deletePet",
                "security": [],
                "responses": { "204": { "description": "Deleted" } }
              }
            }
          },
          "components": {
            "securitySchemes": { "apiKey": { "type": "apiKey", "in": "header", "name": "X-API-Key" } },
            "schemas": {
              "Pet": {
                "type": "object",
                "required": ["name"],
                "properties": {
                  "id": { "type": "integer", "readOnly": true },
                  "name": { "type": "string" },
                  "tag": { "type": ["string", "null"] },
                  "category": { "type": "object", "properties": { "label": { "type": "string" } } },
                  "attributes": { "type": "object", "additionalProperties": { "type": "number" } }
                }
              }
            }
          }
        }
        """;

    readonly string directory = Path.Combine(Path.GetTempPath(), $"cube-integration-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, true);
    }

    static OpenApiSource SourceOf(string json = PetStore, IReadOnlyList<string>? endpoints = null, string? documentUrl = null) =>
        new(JsonNode.Parse(json)!.AsObject(), endpoints, documentUrl);

    [Fact]
    public void ReadsEachSchemaOnceForResponsesAndOnceForEachSentBody()
    {
        var classes = SourceOf().ToClasses();

        Assert.Equal(
            ["Refs.Output.PetCategory", "Refs.Output.Pet", "Http.Requests.ListPetsRequest", "Refs.Input.PetCategory", "Refs.Input.Pet", "Http.Responses.ShowPetByIdResponseOwner", "Http.Responses.ShowPetByIdResponse"],
            classes.Select(dto => $"{dto.Namespace}.{dto.Name}"));
    }

    [Fact]
    public void AReadOnlyPropertyIsNeverSent()
    {
        var classes = SourceOf().ToClasses();

        Assert.Contains("id", classes.Single(dto => dto is { Name: "Pet", Direction: DtoDirection.Output }).Properties.Select(property => property.Key));
        Assert.DoesNotContain("id", classes.Single(dto => dto is { Name: "Pet", Direction: DtoDirection.Input }).Properties.Select(property => property.Key));
    }

    [Fact]
    public void TypesPropertiesFromTheirSchema()
    {
        var pet = SourceOf().ToClasses().Single(dto => dto is { Name: "Pet", Direction: DtoDirection.Output }).Properties.ToDictionary(property => property.Key);

        Assert.True(pet["name"].IsRequired);
        Assert.False(pet["tag"].IsRequired);
        Assert.True(pet["tag"].IsNullable);
        Assert.Equal(new ClassType("PetCategory", OpenApiSource.OutputNamespace), pet["category"].Type);
        Assert.Equal(new MapType(new ScalarType(Scalar.Float)), pet["attributes"].Type);
    }

    [Fact]
    public void DescribesEachOperationForTheClient()
    {
        var client = SourceOf().ToClient();
        var operations = client.Operations.ToDictionary(operation => operation.Name);

        Assert.Equal("https://{tenant}.pets.example/v1", client.Url);
        Assert.Equal("demo", client.ServerVariables.Single().Default);
        Assert.Equal("X-API-Key", client.Authentications["apiKey"].Name);
        Assert.True(operations["ListPets"].RequestInQuery);
        Assert.Equal(",", operations["ListPets"].QueryDelimiters["tags"]);
        Assert.Equal(new ListType(new ClassType("Pet", OpenApiSource.OutputNamespace)), operations["ListPets"].Response);
        Assert.Equal(new ClassType("Pet", OpenApiSource.InputNamespace), operations["CreatePet"].Request);
        Assert.Equal(new ScalarType(Scalar.Int), operations["ShowPetById"].PathParameters.Single().Type);
        Assert.Empty(operations["DeletePet"].Security);
        Assert.Null(operations["DeletePet"].Response);
    }

    [Fact]
    public void GeneratesOnlyTheSelectedEndpoints()
    {
        var source = SourceOf(endpoints: ["createPet", "delete  /pets/{petId}"]);

        Assert.Equal(["CreatePet", "DeletePet"], source.ToClient().Operations.Select(operation => operation.Name));
        Assert.Equal(["Refs.Input.PetCategory", "Refs.Input.Pet", "Refs.Output.PetCategory", "Refs.Output.Pet"], source.ToClasses().Select(dto => $"{dto.Namespace}.{dto.Name}"));
        Assert.Equal(["patch /pets"], SourceOf(endpoints: ["patch /pets"]).UnmatchedEndpoints());
    }

    [Theory]
    [InlineData("https://api.example.test/docs/openapi.json", "v2", "https://api.example.test/docs/v2")]
    [InlineData("https://api.example.test/docs/openapi.json", "/v2/", "https://api.example.test/v2")]
    [InlineData("https://api.example.test/docs/openapi.json", "../v2", "https://api.example.test/v2")]
    [InlineData(null, "/v2", null)]
    public void ARelativeServerUrlIsRelativeToTheDocument(string? documentUrl, string serverUrl, string? expected)
    {
        var json = $$$"""{"openapi": "3.0.3", "info": {"title": "Shop"}, "servers": [{"url": "{{{serverUrl}}}"}], "paths": {}}""";

        Assert.Equal(expected, SourceOf(json, documentUrl: documentUrl).ToClient().Url);
    }

    [Fact]
    public void RefusesTwoSchemasGeneratingTheSameRecord()
    {
        var json = """
            {"openapi": "3.0.3", "info": {"title": "Shop"}, "paths": {}, "components": {"schemas": {
                "Pet": {"type": "object", "properties": {"category": {"type": "object", "properties": {"label": {"type": "string"}}}}},
                "PetCategory": {"type": "object", "properties": {"label": {"type": "string"}}}
            }}}
            """;

        var exception = Assert.Throws<InvalidOperationException>(() => SourceOf(json).ToClasses());
        Assert.Contains("Refs.Output.PetCategory", exception.Message);
    }

    [Theory]
    [InlineData("""{"Loop": {"$ref": "#/components/schemas/Loop"}}""")]
    [InlineData("""{"Ping": {"$ref": "#/components/schemas/Pong"}, "Pong": {"$ref": "#/components/schemas/Ping"}}""")]
    public void RefusesAReferenceCycle(string schemas)
    {
        var json = $$$"""{"openapi": "3.0.3", "info": {"title": "Shop"}, "paths": {}, "components": {"schemas": {{{schemas}}}}}""";

        var exception = Assert.Throws<InvalidOperationException>(() => SourceOf(json).ToClasses());
        Assert.Contains("$ref cycle", exception.Message);
    }

    [Fact]
    public void AnAllOfThatIncludesItselfAddsItsOtherParts()
    {
        var json = """
            {"openapi": "3.0.3", "info": {"title": "Shop"}, "paths": {}, "components": {"schemas": {
                "Pet": {"allOf": [
                    {"$ref": "#/components/schemas/Pet"},
                    {"type": "object", "required": ["name"], "properties": {"name": {"type": "string"}, "parent": {"allOf": [{"$ref": "#/components/schemas/Pet"}]}, "tag": {"$ref": "#/components/schemas/Tag"}}}
                ]},
                "Tag": {"allOf": [{"$ref": "#/components/schemas/Tag"}]}
            }}}
            """;

        var pet = SourceOf(json).ToClasses().Single(dto => dto.Name == "Pet").Properties.ToDictionary(property => property.Key);

        Assert.True(pet["name"].IsRequired);
        Assert.Equal(new ClassType("Pet", OpenApiSource.OutputNamespace), pet["parent"].Type);
        Assert.False(pet["parent"].IsNullable);
        Assert.Equal(MixedType.Instance, pet["tag"].Type);
    }

    [Fact]
    public void TheClientSendsTheConfiguredCredentialWhereTheOperationAcceptsIt()
    {
        var source = new ClientWriter("App.Integration.PetStore", "make:integration", "PetStore").RenderClient(SourceOf().ToClient());

        Assert.Contains("public async Task<IReadOnlyList<global::App.Integration.PetStore.Refs.Output.Pet>?> ListPetsAsync(global::App.Integration.PetStore.Http.Requests.ListPetsRequest? request = null, CancellationToken cancellationToken = default)", source);
        Assert.Contains("""SendAsync("DELETE", "/pets/" + PathValue(petId), null, null, null, [], cancellationToken)""", source);
        Assert.Contains("""if (schemes.Contains("apiKey") && configuration.ApiKey is not null)""", source);
        Assert.Contains("""return "https://{tenant}.pets.example/v1".Replace("{tenant}", configuration.Tenant);""", source);
    }

    [Fact]
    public void TheConfigurationHoldsTheUrlVariablesAndCredentials()
    {
        var source = new ClientWriter("App.Integration.PetStore", "make:integration", "PetStore").RenderConfiguration(SourceOf().ToClient());

        Assert.Contains("""
            public sealed class PetStoreConfiguration(
                string? url = null,
                string? tenant = "demo",
                string? apiKey = null) : ConfigurationElement<PetStoreConfiguration>
            """.ReplaceLineEndings("\n"), source);
    }

    [Fact]
    public void MakeIntegrationWritesTheClientAndItsRecords()
    {
        Directory.CreateDirectory(directory);
        var document = Path.Combine(directory, "openapi.json");
        File.WriteAllText(document, PetStore);

        var output = new StringWriter();
        var status = Terminal.WithInstance(new Terminal(output, output), () => CommandLine.Run(
            ["make:integration", document, "-d", Path.Combine(directory, "PetStore"), "-n", "App.Integration.PetStore", "--lenient"]));

        Assert.Equal(0, status);
        Assert.True(File.Exists(Path.Combine(directory, "PetStore", "PetStoreClient.cs")));
        Assert.Contains("string? Name = null", File.ReadAllText(Path.Combine(directory, "PetStore", "Refs", "Input", "Pet.cs")));
    }

    [Theory]
    [InlineData("""{"swagger": "2.0"}""", "", "not an OpenAPI 3 document")]
    [InlineData(PetStore, "--endpoint=removePet", "No operation matches [removePet]")]
    public void MakeIntegrationRefusesWhatItCannotGenerate(string json, string option, string expected)
    {
        Directory.CreateDirectory(directory);
        var document = Path.Combine(directory, "openapi.json");
        File.WriteAllText(document, json);

        var output = new StringWriter();
        string[] argv = option == "" ? ["make:integration", document] : ["make:integration", document, option];
        var status = Terminal.WithInstance(new Terminal(output, output), () => CommandLine.Run(argv));

        Assert.Equal(1, status);
        Assert.Contains(expected, output.ToString());
    }
}
