using System.Security.Cryptography;
using Cube.Security;

namespace Cube.Tests.Security;

public sealed class EncryptionTests
{
    static readonly string Key = new('k', 40);

    // A ciphertext of "Invoice #42 paid" fixed once: the format cannot change without this test failing
    const string KnownCiphertext = "v2:1CTfO3PFgochAUDMmnwWmznNqTY4BpREBqCHNRVEYLD38uMifcg6rYn19+A=";

    [Fact]
    public void DecryptsWhatItEncrypted()
    {
        var encrypted = Encryption.Encrypt("Invoice #42 paid", Key);

        Assert.StartsWith(Encryption.Prefix, encrypted);
        Assert.NotEqual(encrypted, Encryption.Encrypt("Invoice #42 paid", Key));
        Assert.Equal("Invoice #42 paid", Encryption.Decrypt(encrypted, Key));
    }

    [Fact]
    public void DecryptsAKnownCiphertext()
    {
        Assert.Equal("Invoice #42 paid", Encryption.Decrypt(KnownCiphertext, Key));
    }

    [Fact]
    public void RefusesAnotherKeyOrATamperedValue()
    {
        var encrypted = Encryption.Encrypt("Invoice #42 paid", Key);
        var tampered = encrypted[..^4] + (encrypted[^4] == 'A' ? 'B' : 'A') + encrypted[^3..];

        Assert.ThrowsAny<CryptographicException>(() => Encryption.Decrypt(encrypted, new string('x', 40)));
        Assert.ThrowsAny<CryptographicException>(() => Encryption.Decrypt(tampered, Key));
        Assert.ThrowsAny<CryptographicException>(() => Encryption.Decrypt("v1:abc", Key));
        Assert.ThrowsAny<CryptographicException>(() => Encryption.Decrypt("v2:not base64!", Key));
        Assert.ThrowsAny<CryptographicException>(() => Encryption.Decrypt("v2:AAAA", Key));
    }

    [Fact]
    public void NeedsALongEnoughKey()
    {
        Assert.Throws<InvalidOperationException>(() => Encryption.Encrypt("Invoice", "short"));
    }
}
