using System.Text;

namespace Cube.Env;

// The .env format of dotenv and Docker Compose: values are kept as written, as strings
internal static class DotenvReader
{
    public static IReadOnlyList<KeyValuePair<string, string>> Read(string content, string path)
    {
        var lines = content.ReplaceLineEndings("\n").Split('\n');
        var values = new List<KeyValuePair<string, string>>();

        for (var index = 0; index < lines.Length; index++)
        {
            var number = index + 1;
            var line = lines[index].TrimStart();
            if (line.TrimEnd() == "" || line.StartsWith('#'))
                continue;
            if (line.StartsWith("export ", StringComparison.Ordinal) || line.StartsWith("export\t", StringComparison.Ordinal))
                line = line["export".Length..].TrimStart();

            var separator = line.IndexOf('=');
            if (separator <= 0)
                throw Invalid(path, number, "expected KEY=value");

            var key = line[..separator].TrimEnd();
            if (key.Any(char.IsWhiteSpace))
                throw Invalid(path, number, "a key cannot hold a space");

            var raw = line[(separator + 1)..];
            var trimmed = raw.TrimStart();
            var value = trimmed.Length > 0 && trimmed[0] is '"' or '\''
                ? ReadQuoted(lines, ref index, trimmed, path)
                : ReadUnquoted(raw);

            values.Add(KeyValuePair.Create(key, value));
        }

        return values;
    }

    // A quoted value may span several lines; only double quotes read escapes
    static string ReadQuoted(string[] lines, ref int index, string firstLine, string path)
    {
        var quote = firstLine[0];
        var openedOn = index + 1;
        var value = new StringBuilder();
        var current = firstLine[1..];

        while (true)
        {
            for (var position = 0; position < current.Length; position++)
            {
                var character = current[position];
                if (quote == '"' && character == '\\' && position + 1 < current.Length)
                {
                    value.Append(Unescape(current[++position]));
                    continue;
                }

                if (character != quote)
                {
                    value.Append(character);
                    continue;
                }

                var rest = current[(position + 1)..].Trim();
                if (rest != "" && !rest.StartsWith('#'))
                    throw Invalid(path, index + 1, "only a comment can follow the closing quote");

                return value.ToString();
            }

            index++;
            if (index >= lines.Length)
                throw Invalid(path, openedOn, "the quote opened on this line is never closed");

            value.Append('\n');
            current = lines[index];
        }
    }

    // A comment starts at a "#" that follows a space: "http://shop.test/#top" keeps its anchor
    static string ReadUnquoted(string raw)
    {
        for (var position = 1; position < raw.Length; position++)
        {
            if (raw[position] == '#' && char.IsWhiteSpace(raw[position - 1]))
                return raw[..position].Trim();
        }

        return raw.Trim();
    }

    static string Unescape(char escaped) => escaped switch
    {
        'n' => "\n",
        'r' => "\r",
        't' => "\t",
        '"' => "\"",
        '\\' => "\\",
        _ => $"\\{escaped}",
    };

    static FormatException Invalid(string path, int number, string reason) =>
        new($"Cannot read [{path}] line {number}: {reason} (the line is left out of this message, as it may hold a secret)");
}
