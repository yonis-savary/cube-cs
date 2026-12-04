[← Models](./16-models.md) · [Contents](./README.md) · [Data transfer objects →](./18-data-transfer-objects.md)

# Factories and resources

`Product.Factory()` makes models with fake values (Bogus), one per field, respecting its type,
length and uniqueness. A class extending `ModelFactory<TModel>` is discovered and replaces the
generic one, to give some fields realistic values:

```csharp
public sealed class AgencyFactory : ModelFactory<Agency>
{
    protected override IReadOnlyDictionary<string, object?> Definition(Faker faker) =>
        new Dictionary<string, object?> { ["city"] = faker.PickRandom("Lyon", "Nantes", "Lille") };
}

var draft = Product.Factory().Make();                                   // not saved
var desk = Product.Factory().Create(new Dictionary<string, object?> { ["name"] = "Desk" });
var lyon = Agency.Factory().With("products").Create();                 // saved with a saved product
var same = Product.Factory().WithSeed(42).Make();                       // the same values on every run
```

`Bogus` declares a `Database` type: alias it (`using Faker = Bogus.Faker;`) rather than importing
the whole namespace next to `Cube.Data.Sql`.

## Resources

A resource is how a model leaves the API when its raw fields are not the right shape. It is
injected like any service, and `Of()` presents one model or many:

```csharp
public sealed class ProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new
    {
        id = product.Id,
        label = product.Name.ToUpperInvariant(),
        available = product.InStock,
    };
}

Route.Get("/products/{id}", (Request request, Product product, ProductResource resource) => resource.Of(product));
```

[← Models](./16-models.md) · [Contents](./README.md) · [Data transfer objects →](./18-data-transfer-objects.md)
