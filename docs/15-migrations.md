[← Database and queries](./14-database-and-queries.md) · [Contents](./README.md) · [Models →](./16-models.md)

# Migrations

A migration is a class extending `Migration`. Its name is its identity and its order: name it
after its creation time, and `MigrationManager.CreateMigration()` writes an empty one this way.

```csharp
public sealed class M2026_03_01_120000_CreateSupplier : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("supplier", [
            ModelField.Id(),
            ModelField.String("name", 100).NotNull().Unique(),
            ModelField.Boolean("active").NotNull().Default(true),
            ModelField.Integer("agency_id").References<Agency>("id").OnDeleteCascade(),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("supplier");
}
```

`MigrationManager` finds every class extending `Migration`, sorts them by `Name`, and records the
applied ones in the `__cube_migration` table:

```csharp
var manager = new MigrationManager();                         // the ambient Database
manager.ExecuteAllMigrations();                               // the number applied; throws FailedMigrationException
manager.Rollback(2);                                          // reverts the last two, with Down()
manager.ListPendingMigrations();

MigrationManager.CreateMigration("CreateCourier", "App/Migrations", "App.Migrations");
```

Before it runs, each migration is played on a `DryRunPlan`: the plan checks every table, column
and foreign key against the schema and the changes made before them, and writes nothing. A
migration that fails there touches nothing. A migration that passes it then runs in a transaction:
on SQLite and Postgres a failure rolls it back entirely, while MySQL commits before every schema
change.

A migration is recorded under its class name. Override `Name` to keep the recorded name when you
rename the class, or to adopt a name a database already recorded, so that it does not run again:

```csharp
public sealed class CreateCarrier : Migration
{
    public override string Name => "2025_12_01_120000_create_carrier";

    public override void Up(Plan plan, Database database) => plan.Create("carrier");
}
```

A migration written in SQL extends `RawSqlMigration` and answers `UpScript`, and optionally
`DownScript`.

## Plans

`Plan.ForDatabase(database)` answers the plan of the engine:

| Method | Does |
|---|---|
| `Create(table, fields, additionalSql)` | creates the table, its foreign keys included; an `id` alone without fields |
| `AddColumn(table, field)` | adds the column and its foreign key |
| `AlterColumn(table, column, field)` | renames the column when the field has another name, then changes its type, nullability and default |
| `AddForeignKey(table, column, foreignTable, foreignColumn, onDelete)` | adds a foreign key |
| `AddUniqueIndex(table, columns)` | creates `idx_{table}_{columns}` |
| `RenameField`, `RenameTable` | renames |
| `DropColumn`, `DropConstraint`, `DropTable` | drops; `DropConstraint` also drops an index on SQLite |

SQLite alters little in place: changing a column, adding a foreign key, dropping a column or a
constraint rebuild the table, as SQLite documents. So does adding a column that `ADD COLUMN`
refuses: unique, with an expression as default, or `NOT NULL` without a default. The
rebuild keeps the rows, the indexes, the triggers and the autoincrement sequence, runs with foreign
keys off, then checks they still hold. Inside a transaction of your own it refuses to run while
foreign keys are enforced, since dropping the old table would cascade.

A `DEFAULT` is written as a literal for the engine, never as a bound parameter. MySQL takes a
default on a `JSON` or `TEXT` column only as an expression: the plan puts it in parentheses.

A `String` field without a length is `TEXT` on SQLite and Postgres, and `LONGTEXT` on MySQL, whose
`TEXT` stops at 64 KiB.

[← Database and queries](./14-database-and-queries.md) · [Contents](./README.md) · [Models →](./16-models.md)
