namespace Cube.Web.OpenApi;

internal sealed record DeclaredKeys(IReadOnlyList<string> Nullable, IReadOnlyList<string> Optional, IReadOnlyList<string> Maps)
{
    public static readonly DeclaredKeys None = new([], [], []);

    public IEnumerable<string> All => Nullable.Concat(Optional).Concat(Maps);

    public DeclaredKeys WithNullable(IEnumerable<string> keys) => this with { Nullable = [.. Nullable, .. keys] };
}
