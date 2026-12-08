[← API documentation](./13-api-documentation.md) · [Contents](./README.md) · [Migrations →](./15-migrations.md)

# Database and queries

`Database` is a shared component. Its default instance reads `DatabaseConfiguration`:

```csharp
new DatabaseConfiguration(DatabaseDrivers.Postgres, "shop", "db.internal", 5432, "shop", Env("DB_PASSWORD"));
new DatabaseConfiguration(DatabaseDrivers.Sqlite, "Storage/shop.sqlite");   // relative to the working directory
new DatabaseConfiguration(DatabaseDrivers.Sqlite, null);                    // in memory, for as long as the Database lives
```

Raw SQL takes `{}` placeholders, which become **bound parameters**, never interpolated text. A list
becomes `(@p0, @p1, ...)`:

```csharp
var database = Database.Instance;

database.Exec("UPDATE product SET price = {} WHERE id = {}", 12.5m, 4);
var rows = database.Query("SELECT * FROM product WHERE agency_id IN {}", [agencyIds]);   // wrap a single list in [ ]
var count = database.Scalar("SELECT COUNT(*) FROM product");
```

A placeholder inside quotes is refused, as the value would not be bound. Without values, the SQL
runs as it is, so `'{}'` in a literal is safe. `HasTable()`, `MissingTable()` and `HasField()`
read the engine's catalog.

## Transactions

```csharp
var order = database.Transaction(transaction =>
{
    var saved = Order.InsertRow(data, transaction);
    stock.Decrement(saved, transaction);
    return saved;                       // committed when the callback returns, rolled back if it throws
});

var result = database.SafeTransaction(transaction => Charge(customer, transaction));
if (!result.IsSuccessful)
    Logger.Instance.LogWarning(result.Exception, "Charge failed");
```

A transaction nested in another becomes a savepoint: it rolls back alone. The transaction belongs
to the async flow that opened it: a concurrent request on the same `Database` does not see it,
and a task started inside the callback shares it. `DryRun(() => ...)` runs a callback without
writing anything. `WithConnection(database => ...)` runs a callback on a single connection, for a
setting that holds per connection (`PRAGMA foreign_keys`, `SET FOREIGN_KEY_CHECKS`): a transaction
opened inside it uses that connection.

## Queries

`Query` is an intermediate representation, rendered by the builder of the connection's engine.
Values are always bound; tables, columns, operators and join types are validated.

```csharp
var cheap = Product.Select()
    .Where("price", 20, "<")
    .WhereGroup(group => group.Where("agency_id", null).Or().Where("in_stock", true))
    .Where("name", $"%{Query.EscapeLike(search)}%", "LIKE")
    .Order("name", "ASC")
    .WithLimit(20, 40)
    .Fetch();

Query.Update("product").Set("in_stock", false).Where("id", soldOut).Execute();   // soldOut is a list: IN (...)
var total = Product.Select().Where("agency_id", 2).Count();
```

| Call | Renders |
|---|---|
| `Where(field, list)` | `IN (...)`, `<>` gives `NOT IN`; an empty list gives `1=0` (`1=1` for `NOT IN`) |
| `Where(field, null)` | `IS NULL`, `<>` gives `IS NOT NULL` |
| `Where(field, query, "IN")` | a subquery; on MySQL, one reading the written table goes through a derived table |
| `"LIKE"` operators | always declare `ESCAPE '\'`, to pair with `Query.EscapeLike()` |
| `WithLimit(offset: 10)` | the unbounded limit of the engine: `-1`, `ALL`, `18446744073709551615` |
| `Delete(...).WithLimit(n)` | goes through `rowid` (SQLite) or `ctid` (Postgres), which have no `DELETE ... LIMIT` |

`Fetch()`, `First()`, `ToBunch()` and `Chunk()` read a select, and `Chunk(size)` refuses a size
below 1; `Execute()` runs a write and answers the number of rows written. `Query.Select("table")`
reads `Row` models, which accept any column.

**Column names are format-checked, not authorised.** `Where()`, `Order()`, `FindWhere()` and
`With()` refuse a name that is not an identifier, but accept any column or relation of the
table. Map what a client sends onto an allowlist, never pass a query-string key as is: a
`?sort=password_hash` would let the client sort, or filter, on a secret it never sees.

```csharp
string[] sortable = ["name", "price", "release_date"];
var sort = request.Query.GetValueOrDefault("sort") is string asked && sortable.Contains(asked) ? asked : "name";

var products = Product.Select().Order(sort, "ASC").Fetch();
```

## Raw SQL

Some calls paste a string into the SQL as it is. Interpolating a value into that string, with
`$"..."` or `+`, is **SQL injection**: give the values separately, behind `{}` placeholders, and
they are bound as parameters.

```csharp
var affordable = Product.Select()
    .WhereRaw("price * {} <= {}", 1 + taxRate, budget)   // both values are bound
    .Fetch();
```

| Raw call | What it pastes | Values |
|---|---|---|
| `Database.Exec()`, `Query()`, `Scalar()` and their `Async` twins, given a string | the whole statement | `{}` placeholders |
| `WhereRaw(expression, values)` | one condition of the `WHERE` | `{}` placeholders |
| `SelectExpression(expression, alias)` | one selected column | none: write only constant SQL |
| `ModelField.DefaultExpression(expression)` | the column default of the migration DDL | none: write only constant SQL |

Without values, `{}` is left as it is, as in `Database.Exec()`.

## Engines

| Driver | Package | Notes |
|---|---|---|
| `sqlite` | `Microsoft.Data.Sqlite` | foreign keys on; a `decimal` is bound as a `double` |
| `mysql` | `MySqlConnector` | `utf8mb4`; an `UPDATE` answers the rows it changed, as PDO does |
| `pgsql` | `Npgsql` | session in UTC; a string is bound untyped, so the server infers it as it does a literal |

Another engine costs one class: extend `QueryBuilder` and answer `Supports(driver)`.

## Async calls

Every call reaching the database has an `Async` twin, which takes an optional
`CancellationToken`. Prefer it in a route: a synchronous call holds a thread of the pool while the
database answers.

```csharp
public static async Task<Response> Place(PlacePurchaseRequest request)
{
    var product = await Product.FindAsync(request.Validated<long>("product_id"));
    var purchase = await Database.Instance.TransactionAsync(async transaction =>
    {
        product!.Stock -= 1;
        await product.SaveAsync(transaction);
        return await Purchase.FromDictionary(request.Only(["quantity"])).SaveAsync(transaction);
    });

    return Response.Created(purchase);
}
```

| Synchronous | Async |
|---|---|
| `Query()`, `Exec()`, `Scalar()`, `Insert()`, `HasTable()` | `QueryAsync()`, `ExecAsync()`, `ScalarAsync()`, `InsertAsync()`, `HasTableAsync()` |
| `Transaction()`, `WithConnection()` | `TransactionAsync()`, `WithConnectionAsync()`, with an async callback |
| `Fetch()`, `First()`, `ToBunch()`, `Chunk()`, `Exists()`, `Count()`, `Execute()` | `FetchAsync()`, `FirstAsync()`, `ToBunchAsync()`, `ChunkAsync()`, `ExistsAsync()`, `CountAsync()`, `ExecuteAsync()` |
| `Find()`, `FindWhere()`, `FindOrCreate()`, `Last()`, `Exists()` | `FindAsync()`, `FindWhereAsync()`, `FindOrCreateAsync()`, which returns `(Model, Created)`, `LastAsync()`, `ExistsAsync()` |
| `Save()`, `Patch()`, `Destroy()`, `Reload()`, `Load()`, `LoadMissing()` | `SaveAsync()`, `PatchAsync()`, `DestroyAsync()`, `ReloadAsync()`, `LoadAsync()`, `LoadMissingAsync()` |
| `InsertRow()`, `UpdateRow()`, `DeleteId()`, `DeleteWhere()` | `InsertRowAsync()`, `UpdateRowAsync()`, `DeleteIdAsync()`, `DeleteWhereAsync()` |

Both go through the same code, so they build the same SQL. A model given to a route by its slug
is found asynchronously, and so are the models `Param.Model()` and `Param.Exists()` check while a
route validates its request, and the users the providers of `Authentication` look for. Migrations
and plans stay synchronous: they run from the command line.

[← API documentation](./13-api-documentation.md) · [Contents](./README.md) · [Migrations →](./15-migrations.md)
