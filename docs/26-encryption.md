[← Rate limiting](./25-rate-limiting.md) · [Contents](./README.md) · [Schedules →](./27-schedules.md)

# Encryption

`Encryption.Encrypt()` and `Decrypt()` use AES-256-GCM with a key derived from `APP_KEY`, or from
the key you give. `SecurityHelpers.Encrypt()` and `Decrypt()` are the same, for `using static`.

```csharp
var stored = Encryption.Encrypt(iban);                          // "v2:..."
var iban = Encryption.Decrypt(stored);                          // CryptographicException when tampered
```

[← Rate limiting](./25-rate-limiting.md) · [Contents](./README.md) · [Schedules →](./27-schedules.md)
