using Cube.Core;
using Cube.Data.Models;
using Cube.Env.Sessions;
using Cube.Events;
using Cube.Security.Events;
using Cube.Security.Providers;

namespace Cube.Security;

public sealed class Authentication(AuthenticationConfiguration configuration, Session? session = null, EventDispatcher? events = null)
    : Component<Authentication>
{
    public const string SessionUserId = "session-user-id";
    public const string SessionUserData = "session-user-data";
    public const string SessionUserClass = "session-user-class";

    Model? bearerUser;

    public IAuthenticationProvider Provider { get; } = configuration.Provider;

    EventDispatcher Events => events ?? EventDispatcher.Instance;

    SessionNamespace Storage => (session ?? Session.Instance).Namespace(typeof(Authentication).FullName!);

    public bool Attempt(string login, string? password = null) => SyncPath.Result(AttemptCore(false, login, password));

    public Task<bool> AttemptAsync(string login, string? password = null) => AttemptCore(true, login, password).AsTask();

    async ValueTask<bool> AttemptCore(bool async, string login, string? password)
    {
        if (Provider is not IVerifiesCredentials verifier)
            throw new InvalidOperationException($"[{Provider.GetType().FullName}] cannot verify credentials: Attempt() needs a provider implementing [{typeof(IVerifiesCredentials).FullName}]");

        ResetSession();
        var user = async ? await verifier.AttemptAsync(login, password) : verifier.Attempt(login, password);
        if (user is null)
        {
            new FailedAuthentication(login).Dispatch(Events);
            return false;
        }

        Login(user);
        return true;
    }

    public bool AttemptBearerToken(string token) => SyncPath.Result(AttemptBearerTokenCore(false, token));

    public Task<bool> AttemptBearerTokenAsync(string token) => AttemptBearerTokenCore(true, token).AsTask();

    async ValueTask<bool> AttemptBearerTokenCore(bool async, string token)
    {
        if (Provider is not IVerifiesBearerTokens verifier)
            throw new InvalidOperationException($"[{Provider.GetType().FullName}] cannot verify bearer tokens: AttemptBearerToken() needs a provider implementing [{typeof(IVerifiesBearerTokens).FullName}]");

        var user = async ? await verifier.UserByBearerTokenAsync(token) : verifier.UserByBearerToken(token);
        bearerUser = user is null ? null : Rebuild(user.GetType(), ToSessionData(user));
        return bearerUser is not null;
    }

    public void Login(Model user)
    {
        (session ?? Session.Instance).RegenerateId();
        Storage.Set(SessionUserClass, user.GetType().AssemblyQualifiedName);
        Storage.Set(SessionUserData, ToSessionData(user));
        Storage.Set(SessionUserId, user.GetId());

        new AuthenticatedUser(user, user.GetId()).Dispatch(Events);
        new LoggedInUser(user, user.GetId()).Dispatch(Events);
    }

    public bool LoginById(object id) => SyncPath.Result(LoginByIdCore(false, id));

    public Task<bool> LoginByIdAsync(object id) => LoginByIdCore(true, id).AsTask();

    async ValueTask<bool> LoginByIdCore(bool async, object id)
    {
        if ((async ? await Provider.UserByIdAsync(id) : Provider.UserById(id)) is not { } user)
            return false;

        Login(user);
        return true;
    }

    public void Logout()
    {
        bearerUser = null;
        if (!IsLogged())
            return;

        var user = User();
        var userId = UserId();
        ResetSession();
        (session ?? Session.Instance).RegenerateId();

        new LoggedOutUser(user, userId).Dispatch(Events);
    }

    public bool Refresh() => SyncPath.Result(RefreshCore(false));

    public Task<bool> RefreshAsync() => RefreshCore(true).AsTask();

    async ValueTask<bool> RefreshCore(bool async)
    {
        if (bearerUser is not null)
            return true;
        if (Storage.Get(SessionUserData) is null || UserId() is not { } id)
            return false;

        if ((async ? await Provider.UserByIdAsync(id) : Provider.UserById(id)) is not { } user)
        {
            Logout();
            return false;
        }

        Storage.Set(SessionUserClass, user.GetType().AssemblyQualifiedName);
        Storage.Set(SessionUserData, ToSessionData(user));
        return true;
    }

    public bool IsLogged() => bearerUser is not null || Storage.Get(SessionUserData) is not null;

    public Model User()
    {
        if (bearerUser is not null)
            return bearerUser;
        if (Storage.Get(SessionUserData) is not IReadOnlyDictionary<string, object?> data)
            throw new InvalidOperationException("Cannot retrieve data of an unauthenticated user: check IsLogged() first");

        var userClass = Storage.Get<string>(SessionUserClass)!;
        return Rebuild(Type.GetType(userClass, throwOnError: true)!, data);
    }

    public TUser User<TUser>() where TUser : Model => User() as TUser
        ?? throw new InvalidCastException($"The authenticated user is a [{User().GetType().Name}], not a [{typeof(TUser).Name}]");

    public object? UserId() => bearerUser is not null ? bearerUser.GetId() : Storage.Get(SessionUserId);

    Dictionary<string, object?> ToSessionData(Model user)
    {
        var data = user.ToDictionary();
        foreach (var field in Provider.CredentialFields)
            data.Remove(field);

        return data;
    }

    static Model Rebuild(Type userType, IReadOnlyDictionary<string, object?> data) =>
        Model.Instanciate(userType).Fill(data).MarkAsPersisted();

    void ResetSession() => Storage.Unset(SessionUserClass, SessionUserData, SessionUserId);
}
