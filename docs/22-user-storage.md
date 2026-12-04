[← Authentication](./21-authentication.md) · [Contents](./README.md) · [Remember me →](./23-remember-me.md)

# User storage

A `UserStorage<TSelf>` is a `Storage` directory per logged user, under
`Storage/<namespace>/<class>/<hash of the user id>`:

```csharp
public sealed class AvatarStorage(Storage storage) : UserStorage<AvatarStorage>(storage);

request.GetUpload("avatar")!.Move(AvatarStorage.Instance.Storage);
```

It throws when nobody is logged. `UserComponent<TSelf>` is the same mechanism for any component
that depends on the user: implement `GetUserInstance(userId, userHash)`.

[← Authentication](./21-authentication.md) · [Contents](./README.md) · [Remember me →](./23-remember-me.md)
