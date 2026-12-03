using Cube.Data.Models;
using Cube.Data.Models.Relations;

namespace Cube.Tests.Data.Models;

public sealed class Product : Model<Product>, IModelDescriptor
{
    public static string Table => "product";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("name", 100).NotNull(),
        ModelField.Decimal("price", 10, 2),
        ModelField.Boolean("in_stock").NotNull().Default(true),
        ModelField.Date("release_date"),
        ModelField.Datetime("created_at"),
        ModelField.Jsonb("metadata"),
        ModelField.Integer("agency_id").References<Agency>("id").OnDeleteSetNull());

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Name { get => Get<string>("name"); set => Set("name", value); }

    public decimal? Price { get => Get<decimal?>("price"); set => Set("price", value); }

    public bool InStock { get => Get<bool>("in_stock"); set => Set("in_stock", value); }

    public DateOnly? ReleaseDate { get => Get<DateOnly?>("release_date"); set => Set("release_date", value); }

    public DateTime? CreatedAt { get => Get<DateTime?>("created_at"); set => Set("created_at", value); }

    public object? Metadata { get => Get("metadata"); set => Set("metadata", value); }

    public long? AgencyId { get => Get<long?>("agency_id"); set => Set("agency_id", value); }

    public HasOne<Agency> Agency => HasOne<Agency>("agency", "agency_id", "id");
}
