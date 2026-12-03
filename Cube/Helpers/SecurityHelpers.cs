namespace Cube.Helpers;

public static class SecurityHelpers
{
    public static string Encrypt(string content, string? key = null) => Security.Encryption.Encrypt(content, key);

    public static string Decrypt(string encrypted, string? key = null) => Security.Encryption.Decrypt(encrypted, key);
}
