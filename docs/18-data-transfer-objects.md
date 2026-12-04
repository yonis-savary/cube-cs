[← Factories and resources](./17-factories-and-resources.md) · [Contents](./README.md) · [Storage and caching →](./19-storage-and-caching.md)

# Data transfer objects

`make:dto` turns a payload you receive into C# records, read by `System.Text.Json`:

```sh
./App make:dto https://api.shop.test/orders/1 --name Order --header "Authorization: Bearer abc"
./App make:dto '{"id": 4, "customer": {"name": "Ada"}}' --name Order -d Integration/Dtos
```

```csharp
public sealed record Order(
    [property: JsonPropertyName("id")] long? Id,
    [property: JsonPropertyName("customer")] OrderCustomer? Customer);

var order = JsonSerializer.Deserialize<Order>(json);
```

Each nested object gets its own record, named after its parent and its key (`OrderCustomer`,
`OrderCustomerAddress`). Every property is nullable, since a sample shows one value of each key.
The records go to `Integration/Dtos` in your project unless `--directory` and `--namespace` say
otherwise.

## Clients from an OpenAPI document

`make:integration` reads an OpenAPI 3 document (a file or a URL) and writes a typed client:

```sh
./App make:integration https://api.pets.test/openapi.json --client-name PetStore
```

| Written | Holds |
|---|---|
| `Refs/Output/*.cs` | a record per object schema, to read responses (`writeOnly` properties left out) |
| `Refs/Input/*.cs` | a record per schema a request sends (`readOnly` left out), an optional property left null is not sent |
| `Http/Requests`, `Http/Responses` | the inline bodies and the query strings of each operation |
| `PetStoreConfiguration.cs` | the URL, the server variables and one credential per security scheme |
| `PetStoreClient.cs` | one async method per operation |

```csharp
var client = new PetStoreClient(new PetStoreConfiguration(apiKey: "secret"));
var pets = await client.ListPetsAsync(new ListPetsRequest(Limit: 20));
var created = await client.CreatePetAsync(new Refs.Input.Pet("Rex"));
using var deleted = await client.DeletePetAsync(7);                    // no JSON answer: the HttpResponseMessage
```

The client is injected like any service, its configuration resolved from yours. A JSON answer that
is not a success throws an `HttpRequestException` carrying its status. Its second constructor
parameter, an `HttpMessageHandler`, lets a test answer in place of the API.

| Option | Does |
|---|---|
| `--endpoint <operationId or "METHOD /path">` | only this operation and the schemas it uses (repeatable) |
| `--lenient` | every property optional and nullable, whatever the document requires |
| `--client-name <Name>` | `<Name>Client`, `<Name>Configuration`, the last segment of the namespace by default |
| `--header "Name: value"` | sent when fetching the document |

The default directory is `Integration/<document title>`. `oauth2` and `openIdConnect` schemes are
not run: the configured credential is sent as a bearer token.

[← Factories and resources](./17-factories-and-resources.md) · [Contents](./README.md) · [Storage and caching →](./19-storage-and-caching.md)
