using Cube.Core;
using Cube.Data.Models;

namespace Cube.Security.Providers;

public class PasswordAuthentication(Type model, IReadOnlyList<string> loginFields, string passwordField, string? saltField = null)
    : ModelAuthentication(model), IVerifiesCredentials
{
    // Hash of a random value nobody knows, with PHP's default bcrypt cost: an unknown login costs one verification, like a known one
    const string DecoyHash = "$2y$12$vBUoAnEM4IjmK9UXG/XQ0us4Q8iTt15U1gV4HPqSVC.58o6tWl0Za";

    public const int WorkFactor = 12;

    public IReadOnlyList<string> LoginFields { get; } = loginFields.Count > 0
        ? loginFields
        : throw new ArgumentException("PasswordAuthentication needs at least one login field", nameof(loginFields));

    public string PasswordField { get; } = passwordField;

    public string? SaltField { get; } = saltField;

    public override IReadOnlyList<string> CredentialFields => SaltField is null ? [PasswordField] : [PasswordField, SaltField];

    public static string HashPassword(string password, string? salt = null) =>
        BCrypt.Net.BCrypt.HashPassword(password + salt, WorkFactor);

    public Model? Attempt(string identifier, string? password = null) => SyncPath.Result(AttemptCore(false, identifier, password));

    public Task<Model?> AttemptAsync(string identifier, string? password = null) => AttemptCore(true, identifier, password).AsTask();

    async ValueTask<Model?> AttemptCore(bool async, string identifier, string? password)
    {
        password ??= "";
        var prototype = Model.Instanciate(ModelType);
        var table = prototype.GetTable();

        var candidates = await Model.SelectQuery<Model>(prototype)
            .WhereGroup(group =>
            {
                foreach (var (field, index) in LoginFields.Select((field, index) => (field, index)))
                {
                    if (index > 0)
                        group.Or();
                    group.Where(field, identifier, "=", table);
                }
            })
            .WithLimit(2)
            .FetchCore(async, null, default);

        if (candidates.Count != 1)
            return Decoy(password);

        var user = candidates[0];
        var storedHash = Convert.ToString(user.Get(PasswordField), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        if (storedHash == "")
            return Decoy(password);

        var salted = password + (SaltField is null ? "" : Convert.ToString(user.Get(SaltField), System.Globalization.CultureInfo.InvariantCulture));
        return Verify(salted, storedHash) ? WithoutCredentials(user) : null;
    }

    protected override async ValueTask<Model?> UserByIdCore(bool async, object id) =>
        await base.UserByIdCore(async, id) is { } user ? WithoutCredentials(user) : null;

    protected Model WithoutCredentials(Model user)
    {
        foreach (var field in CredentialFields)
            user.Data.Remove(field);

        return user;
    }

    static Model? Decoy(string password)
    {
        Verify(password, DecoyHash);
        return null;
    }

    static bool Verify(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
