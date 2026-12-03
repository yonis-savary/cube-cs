using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.Tests.Security;

public sealed class Customer : Model<Customer>, IModelDescriptor
{
    // Hashed by PHP's password_hash(), so the port is proven to verify the hashes Cube PHP stored
    public const string PhpHashOfCorrectHorse = "$2y$12$A/xBZjAoWXNaWz9EEWhO2uS53rE80i2E2DOGN0Iz1OoNTNzKIXDnu";
    public const string PhpHashOfPepperSecretSaltedWithNaCl = "$2y$12$1ztkwWHZA0WWLX3C0XIdYeSpTv.WeWrgc5SSGzghFUgIyU/RIqT16";

    public static string Table => "customer";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("email", 100).NotNull(),
        ModelField.String("login", 100).NotNull(),
        ModelField.String("password", 100),
        ModelField.String("salt", 100),
        ModelField.String("api_token", 100));

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Email { get => Get<string>("email"); set => Set("email", value); }

    public string Login { get => Get<string>("login"); set => Set("login", value); }

    public string? Password { get => Get<string?>("password"); set => Set("password", value); }

    public string? Salt { get => Get<string?>("salt"); set => Set("salt", value); }

    public string? ApiToken { get => Get<string?>("api_token"); set => Set("api_token", value); }

    public static void CreateTable(Database database) =>
        Plan.ForDatabase(database).Create(Table, [.. Fields.Values]);
}
