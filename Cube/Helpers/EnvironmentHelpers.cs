using System.Text;
using Cube.Env;

namespace Cube.Helpers;

public static class EnvironmentHelpers
{
    static readonly string[] DebugEnvironments = ["debug", "dev", "development", "local", "test", "testing"];

    public static string? Env(string key, string? @default = null) => AppEnvironment.Instance.Get(key, @default);

    public static string? EnvironmentName() => Env("env") ?? Env("environment");

    public static bool IsProduction() => (EnvironmentName() ?? "debug").StartsWith("prod", StringComparison.OrdinalIgnoreCase);

    // A staging or preprod environment often faces real users, so only an environment named as a development one is debug
    public static bool IsDebug() => DebugEnvironments.Contains((EnvironmentName() ?? "").ToLowerInvariant());

    public static string AppKey(string? key = null)
    {
        key ??= Env("APP_KEY");
        if (string.IsNullOrEmpty(key))
            throw new InvalidOperationException("No app key given nor configured: set APP_KEY");
        var length = Encoding.UTF8.GetByteCount(key);
        if (length < 32)
            throw new InvalidOperationException($"The app key holds {length} bytes, at least 32 are expected");

        return key;
    }
}
