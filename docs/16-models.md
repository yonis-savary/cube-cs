[← Migrations](./15-migrations.md) · [Contents](./README.md) · [Factories and resources →](./17-factories-and-resources.md)

# Models

cube-cs is database-first: the database is the reference, and neither the framework nor your
application imposes its naming rules on it. You can start from an existing database and generate
its models without renaming a table, a column or a key.

A model is a descriptor: its table, its primary key and its fields, as static members. Properties
read and write `Data` through `Get<T>()` and `Set()`, which converts the value to the field's type.

```csharp
public sealed partial class Product : Model<Product>, IModelDescriptor
{
    public static string Table => "product";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("name", 100).NotNull(),
        ModelField.Decimal("price", 10, 2),
        ModelField.Boolean("in_stock").NotNull().Default(true),
        ModelField.Datetime("created_at"),
        ModelField.Integer("agency_id").References<Agency>("id"));

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Name { get => Get<string>("name"); set => Set("name", value); }

    public decimal? Price { get => Get<decimal?>("price"); set => Set("price", value); }

    public HasOne<Agency> Agency => HasOne<Agency>("agency", fromColumn: "agency_id", toColumn: "id");
}

public sealed partial class Agency : Model<Agency>, IModelDescriptor
{
    // ...
    public HasMany<Product> Products => HasMany<Product>("products", fromColumn: "id", toColumn: "agency_id");
}
```

Here is the lifecycle of a model:

```csharp
var desk = new Product { Name = "Desk", Price = 120m }.Save();   // inserted, then reloaded with its id and defaults
desk.Price = 99m;
desk.Save();                                                     // updates the changed fields only

var found = Product.Find(desk.Id);
var lyon = Agency.FindOrCreate(new Dictionary<string, object?> { ["name"] = "Lyon" }, out var created);
found?.Destroy();
```

| Static | Does |
|---|---|
| `Select(params with)`, `Insert()`, `Update()`, `Delete()` | a `Query<TModel>` on the table |
| `Find(id, with, database)`, `FindWhere(conditions, ...)` | the first match, or `null` |
| `Exists(id)`, `ExistsWhere(conditions)`, `Last(key)` | |
| `FindOrCreate(conditions, out created, extras)` | finds, or inserts conditions and extras; extras are saved either way |
| `InsertRow(data)`, `UpdateRow(id, data)`, `DeleteId(id)`, `DeleteWhere(conditions)` | write from a dictionary |
| `FromDictionary(data)` | a new, unsaved model, relations included |
| `ToObjectParam(relations)`, `FromRequest(request, forced, forbidden, relations)` | the validation rule of the model, and a model built from a valid request, see [Building a model from a request](#building-a-model-from-a-request) |

An instance has `Save()`, `Destroy()`, `Reload()`, `Patch(data)`, `Merge(data or request)` (known
fields only), `Replicate()` (without its primary key), `ToDictionary()`, and `Data`, `Original`
and `IsPersisted`.

`FromDictionary()`, `InsertRow()`, `UpdateRow()`, `Patch()` and `Merge(data)` write every field
they are given, primary key included, without validation. Never hand them `request.All()`: a
client would set `is_admin` or another row's `id`. Give them validated values, with
`request.Only([...])` or `FromRequest()`. `ToDictionary()` answers every field, so a model returned
as is from a route exposes all its columns: answer a [resource](./17-factories-and-resources.md) for
anything holding a secret.

## Relations

```csharp
var products = Product.Select("agency").Fetch();              // a HasOne is a LEFT JOIN
var agencies = Agency.Select("products").Fetch();             // a HasMany is one extra query for every row
var product = Product.Find(4, ["agency.products"]);           // nested, with dots

var name = product.Agency.Value?.Name;                        // throws when the relation is not loaded
product.LoadMissing("agency");                                // Load() reloads, LoadMissing() skips what is loaded
product.IsLoaded("agency.products");
```

A joined `HasOne` without a matching row is `null`. `Bind(model)` attaches a related model, saved
when its owner is saved: `Agency.FromDictionary` with a `products` list binds them this way.

## In routes and requests

A callback parameter typed as a model is found by its primary key, `404` when the key is unknown
or does not convert. In a request, `Param.Model<Agency>()` turns a key into the model, and
`Param.Exists<Agency>()` only checks it:

```csharp
router.AddRoutes(Route.Get("/products/{id}", (Request request, Product product) => product));

public sealed class AttachProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["agency"] = Param.Model<Agency>(),                   // validated value: the Agency
        ["supplier_id"] = Param.Exists<Supplier>(nullable: true).Optional(),
    });
}
```

### Building a model from a request

`FromRequest` validates the request against the fields of the model and builds an unsaved model.
The primary key is dropped, and so are the fields listed in `forbidden`:

```csharp
var user = User.FromRequest(request, forced: new Dictionary<string, object?> { ["agency_id"] = agency.Id }, forbidden: ["is_admin"]);
```

Relations are refused unless you name them in `relations`, because a related model is saved with
its owner: a `roles` list accepted from a registration form would let the client pick its roles.
A dotted entry of `forbidden` drops a field of an accepted relation:

```csharp
var product = Product.FromRequest(request, relations: ["agency"], forbidden: ["agency.city"]);
```

`ToObjectParam(relations: [...])` follows the same rule, and an unknown relation name throws.

Each field is checked by the rule of its type: a `Decimal` field takes a number or a numeric
string (`12.5`, `"12.50"`), and `"abc"` is a validation error, not an exception.

A model returned by a callback, alone or in a list, is written as JSON by `ToDictionary()`:

| Field type | C# value | JSON output |
|---|---|---|
| `String` | `string` | string |
| `Integer`, `Float`, `Boolean` | `long`, `double`, `bool` | number, boolean |
| `Decimal` | `decimal` | string, with the scale of the field: `"120.00"` on every driver |
| `Date` | `DateOnly` | `"2026-04-15"` |
| `Datetime`, `Timestamp` | `DateTime`, UTC | `"2026-03-01T10:30:00+01:00"`, in the application timezone, see [Dates and timezone](./16-models.md#dates-and-timezone) |
| `Json`, `Jsonb` | dictionaries, lists and scalars | as is |

## Dates and timezone

The database stores UTC and a model holds a `DateTime` of kind `Utc`. The application works in its
own timezone, set with `DateTimeConfiguration`, UTC without one

```csharp
new DateTimeConfiguration(timezone: Env("APP_TIMEZONE"));   // APP_TIMEZONE=Europe/Paris
new DateTimeConfiguration(outputFormat: "yyyy-MM-dd HH:mm:ss");   // how a date with a time is answered, RFC 3339 by default
```

A name that is not a timezone identifier (`Europe/Paris`, `UTC`) throws when the configuration is
built. The timezone applies at the edges, never to what a model holds:

| Where | What happens |
|---|---|
| a model field is given a string or a `DateTime` without offset nor kind | read in the application timezone, kept in UTC |
| a model field is given a value with an offset, a `DateTime` of kind `Utc` or `Local` | converted to UTC |
| a model is read from the database | the stored time is read as UTC |
| a model, a `DateTime` or a `DateTimeOffset` is written in a JSON response or a websocket message | converted to the application timezone, written with `outputFormat` |
| the scheduler matches its cron expressions | against the time of the application timezone |

```csharp
// APP_TIMEZONE=Europe/Paris
meeting.StartsAt = new DateTime(2026, 12, 1, 10, 0, 0);   // 10:00 in Paris, held as 09:00 UTC
meeting.Save();                                           // stored 2026-12-01 09:00:00
Response.Json(meeting);                                   // "starts_at": "2026-12-01T10:00:00+01:00"
DateTimeConfiguration.Resolve().Now();                    // the current time in Paris
DateTimeConfiguration.Resolve().ToApplicationTime(meeting.StartsAt!.Value);   // a DateTimeOffset in Paris
```

A time that a daylight saving change skips is moved forward: 02:30 on the last Sunday of
March in Paris becomes 03:30. An `outputFormat` that is not RFC 3339 (`yyyy-MM-dd'T'HH:mm:sszzz`,
`yyyy-MM-dd'T'HH:mm:ss.fffzzz`, `o`) answers model times as plain strings in the OpenAPI document.

What is left to you:

- `Where()` and `Set()` of a query write a `DateTime` without kind as is, as the stored UTC time; a
  raw query answers the stored UTC time without kind.
- a SQL date function groups by UTC days (`DATE(starts_at)`): prefer bounds computed in C#.
- a `Date` field is a calendar day and is never converted.

## Model generation

`ModelGenerator` reads the schema of a database and writes one `partial` model per table:

```csharp
ModelGenerator.GenerateInto("App/Models", "App.Models");      // Agency.g.cs, Product.g.cs...
```

`Product.g.cs` is rewritten entirely on every generation, and anything hand-written goes in
`Product.cs`, the other half of the same `partial class`:

```csharp
// <auto-generated />
#nullable enable

public partial class Product : Model<Product>, IModelDescriptor
{
    public static string Table => "product";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("name", 100).NotNull(),
        ModelField.Decimal("price", 10, 2),
        ModelField.Boolean("in_stock").NotNull().Default(true),
        ModelField.Integer("agency_id").References<Agency>("id").OnDeleteSetNull());

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Name { get => Get<string>("name"); set => Set("name", value); }

    public decimal? Price { get => Get<decimal?>("price"); set => Set("price", value); }

    // ...

    public HasOne<Agency> Agency => HasOne<Agency>("_agency_id", "agency_id", "id");
}
```

- **Relation names derive from the schema and cannot collide with it**: a `HasOne` is named after
  its column with a leading `_` (`_agency_id`), so a column named `agency` in the same table never
  clashes with it, and `With()` and the JSON keys use that name; a `HasMany` after the referencing class without the owner's name, in the plural
  (`AgencyUser` on `User` gives `agencies`).
- **Properties are in PascalCase.** A `HasOne` property drops the `_id` of its column. A name
  taken by the class, a column or a member of `Model` gets a suffix: `Value` for a column (a
  `data` column gives `DataValue`), `Relation` for a relation.
- The migration table is left out. The generator reads lengths, decimal precisions, defaults
  (literals and expressions), generated columns and the `ON DELETE` of foreign keys.
- **A table or column name that is not a C# identifier is refused** (letters, digits and `_`, not
  starting with a digit): it would become a class, property and file name, so a crafted name
  could inject code or write outside the directory. The generator throws before writing any file.

[← Migrations](./15-migrations.md) · [Contents](./README.md) · [Factories and resources →](./17-factories-and-resources.md)
