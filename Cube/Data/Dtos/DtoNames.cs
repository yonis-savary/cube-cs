using System.Text.RegularExpressions;

namespace Cube.Data.Dtos;

public static partial class DtoNames
{
    static readonly HashSet<string> RecordMembers = ["EqualityContract", "Equals", "GetHashCode", "ToString", "Deconstruct", "PrintMembers", "GetType", "MemberwiseClone", "Finalize"];

    public static bool IsTypeName(string name) => TypeNameFormat().IsMatch(name);

    public static string PascalCase(string key)
    {
        var words = WordSeparator().Split(key).Where(word => word.Length > 0).ToArray();
        if (words.Length == 0)
            throw new ArgumentException($"Cannot derive a C# name from [{key}]: it holds no letter nor digit", nameof(key));

        var name = string.Concat(words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        return char.IsDigit(name[0]) ? $"_{name}" : name;
    }

    public static string Unique(string candidate, ISet<string> taken, string suffix = "")
    {
        var name = candidate;
        for (var attempt = 1; taken.Contains(name); attempt++)
            name = suffix != "" && attempt == 1 ? candidate + suffix : $"{candidate}{suffix}{attempt}";

        taken.Add(name);
        return name;
    }

    public static IReadOnlyDictionary<string, string> PropertyNamesOf(DtoClass dto)
    {
        var taken = new HashSet<string>(RecordMembers) { dto.Name };
        return dto.Properties.ToDictionary(property => property.Key, property => Unique(PascalCase(property.Key), taken, "Value"));
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$")]
    private static partial Regex TypeNameFormat();

    [GeneratedRegex("[^A-Za-z0-9]+")]
    private static partial Regex WordSeparator();
}
