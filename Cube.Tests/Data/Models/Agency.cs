using Cube.Data.Models;
using Cube.Data.Models.Relations;

namespace Cube.Tests.Data.Models;

public sealed class Agency : Model<Agency>, IModelDescriptor
{
    public static string Table => "agency";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("name", 100).NotNull(),
        ModelField.String("city", 100));

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Name { get => Get<string>("name"); set => Set("name", value); }

    public string? City { get => Get<string?>("city"); set => Set("city", value); }

    public HasMany<Product> Products => HasMany<Product>("products", "id", "agency_id");
}
