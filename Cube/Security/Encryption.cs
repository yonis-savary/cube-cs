using System.Security.Cryptography;
using System.Text;
using Cube.Helpers;

namespace Cube.Security;

public static class Encryption
{
    public const string Prefix = "v2:";

    const int NonceLength = 12;
    const int TagLength = 16;

    public static string Encrypt(string content, string? key = null)
    {
        var plaintext = Encoding.UTF8.GetBytes(content);
        var data = new byte[NonceLength + TagLength + plaintext.Length];
        var nonce = data.AsSpan(0, NonceLength);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(DeriveKey(key), TagLength);
        aes.Encrypt(nonce, plaintext, data.AsSpan(NonceLength + TagLength), data.AsSpan(NonceLength, TagLength));

        return Prefix + Convert.ToBase64String(data);
    }

    public static bool Supports(string encrypted) => encrypted.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Decrypt(string encrypted, string? key = null)
    {
        var derivedKey = DeriveKey(key);
        if (!Supports(encrypted))
            throw new CryptographicException($"Cannot decrypt a value that does not start with [{Prefix}]");

        var data = new byte[encrypted.Length];
        if (!Convert.TryFromBase64String(encrypted[Prefix.Length..], data, out var length))
            throw new CryptographicException("Cannot decrypt a value whose payload is not valid base64");
        if (length < NonceLength + TagLength)
            throw new CryptographicException($"Cannot decrypt a payload of {length} bytes: at least {NonceLength + TagLength} are expected");

        var nonce = data.AsSpan(0, NonceLength);
        var tag = data.AsSpan(NonceLength, TagLength);
        var ciphertext = data.AsSpan(NonceLength + TagLength, length - NonceLength - TagLength);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(derivedKey, TagLength);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);

        return Encoding.UTF8.GetString(plaintext);
    }

    // The same derivation as Cube PHP, so each framework reads what the other encrypted
    static byte[] DeriveKey(string? key) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(EnvironmentHelpers.AppKey(key)), 32, [], "cube-encryption"u8.ToArray());
}
