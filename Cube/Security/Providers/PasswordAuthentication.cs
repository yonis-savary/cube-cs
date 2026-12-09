using System.Security.Cryptography;
using Cube.Core;
using Cube.Data.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Cube.Security.Providers;

public class PasswordAuthentication(Type model, IReadOnlyList<string> loginFields, string passwordField)
    : ModelAuthentication(model), IVerifiesCredentials
{
    // PBKDF2-HMAC-SHA512 iterations, as OWASP recommends: above the 100 000 of ASP.NET Core Identity's default
    public const int IterationCount = 210_000;

    static readonly PasswordHasher<object> Hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = IterationCount }));

    // The hasher reads nothing from the user it is given
    static readonly object AnyUser = new();

    // Hash of a random value nobody knows: an unknown login costs one verification, like a known one
    static readonly Lazy<string> DecoyHash = new(() => HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

    public IReadOnlyList<string> LoginFields { get; } = loginFields.Count > 0
        ? loginFields
        : throw new ArgumentException("PasswordAuthentication needs at least one login field", nameof(loginFields));

    public string PasswordField { get; } = passwordField;

    public override IReadOnlyList<string> CredentialFields => [PasswordField];

    public static string HashPassword(string password) => Hasher.HashPassword(AnyUser, password);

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

        return Verify(password, storedHash) ? WithoutCredentials(user) : null;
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
        Verify(password, DecoyHash.Value);
        return null;
    }

    // A hash made with fewer iterations still verifies: SuccessRehashNeeded is a success
    static bool Verify(string password, string hash)
    {
        try
        {
            return Hasher.VerifyHashedPassword(AnyUser, hash, password) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
