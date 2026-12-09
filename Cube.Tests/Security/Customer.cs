using Cube.Data.Models;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;
using Cube.Security.Providers;

namespace Cube.Tests.Security;

public sealed class Customer : Model<Customer>, IModelDescriptor
{
    // Hashed once per test run: a hash costs its full iteration count
    public static readonly string HashOfCorrectHorse = PasswordAuthentication.HashPassword("correct horse");

    public static string Table => "customer";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("email", 100).NotNull(),
        ModelField.String("login", 100).NotNull(),
        ModelField.String("password", 100),
        ModelField.String("api_token", 100));

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Email { get => Get<string>("email"); set => Set("email", value); }

    public string Login { get => Get<string>("login"); set => Set("login", value); }

    public string? Password { get => Get<string?>("password"); set => Set("password", value); }

    public string? ApiToken { get => Get<string?>("api_token"); set => Set("api_token", value); }

    public static void CreateTable(Database database) =>
        Plan.ForDatabase(database).Create(Table, [.. Fields.Values]);
}
