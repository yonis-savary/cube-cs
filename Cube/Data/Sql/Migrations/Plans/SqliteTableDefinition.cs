using System.Text.RegularExpressions;

namespace Cube.Data.Sql.Migrations.Plans;

public sealed partial class SqliteTableDefinition(IEnumerable<string> definitions, string options = "")
{
    static readonly string[] TableConstraintKeywords = ["CONSTRAINT", "PRIMARY", "UNIQUE", "CHECK", "FOREIGN"];

    static readonly (string Opening, string Closing)[] Enclosings = [("--", "\n"), ("/*", "*/"), ("'", "'"), ("\"", "\""), ("`", "`"), ("[", "]")];

    static readonly string[] SelfEscapingQuotes = ["'", "\"", "`"];

    public List<string> Definitions { get; } = [.. definitions];

    public string Options { get; } = options;

    public static SqliteTableDefinition FromSql(string sql)
    {
        var definitions = new List<string>();
        var depth = 0;
        var start = 0;

        for (var position = 0; position < sql.Length; position++)
        {
            var skipped = SkipQuotedOrComment(sql, position);
            if (skipped != position)
            {
                position = skipped - 1;
                continue;
            }

            switch (sql[position])
            {
                case '(' when depth++ == 0:
                    start = position + 1;
                    break;
                case ',' when depth == 1:
                    definitions.Add(sql[start..position].Trim());
                    start = position + 1;
                    break;
                case ')' when --depth == 0:
                    definitions.Add(sql[start..position].Trim());
                    return new SqliteTableDefinition(definitions, sql[(position + 1)..].Trim());
            }
        }

        throw new ArgumentException($"Could not find the definitions of [{sql}], expected a CREATE TABLE statement");
    }

    public static IReadOnlyList<(string Token, bool Quoted)> Tokenize(string definition)
    {
        var tokens = new List<(string, bool)>();

        for (var position = 0; position < definition.Length; position++)
        {
            var skipped = SkipQuotedOrComment(definition, position);
            if (skipped != position)
            {
                var opening = definition[position];
                if (opening is '"' or '`' or '[')
                    tokens.Add((UnquoteIdentifier(definition, position, skipped), true));

                position = skipped - 1;
                continue;
            }

            var word = Word().Match(definition, position);
            if (!word.Success)
                continue;

            tokens.Add((word.Value, false));
            position += word.Length - 1;
        }

        return tokens;
    }

    public static bool IsTableConstraint(string definition) =>
        Tokenize(definition) is [var (first, quoted), ..] && !quoted && TableConstraintKeywords.Contains(first.ToUpperInvariant());

    public static string? GetColumnName(string definition) =>
        IsTableConstraint(definition) ? null : Tokenize(definition).Select(token => token.Token).FirstOrDefault();

    public static bool HasKeyword(string? definition, string keyword) =>
        definition is not null && Tokenize(definition).Any(token => !token.Quoted && token.Token.Equals(keyword, StringComparison.OrdinalIgnoreCase));

    public static bool Mentions(string definition, string identifier) =>
        Tokenize(definition).Any(token => token.Token.Equals(identifier, StringComparison.OrdinalIgnoreCase));

    public string? GetColumn(string column) => FindColumn(column) is { } index ? Definitions[index] : null;

    public SqliteTableDefinition ReplaceColumn(string column, string definition)
    {
        var index = FindColumn(column) ?? throw new ArgumentException($"Could not find the [{column}] column definition");
        Definitions[index] = definition;
        return this;
    }

    // Columns come before table constraints in SQLite's grammar
    public SqliteTableDefinition AddColumn(string definition)
    {
        var position = Definitions.FindLastIndex(existing => !IsTableConstraint(existing)) + 1;
        Definitions.Insert(position, definition);
        return this;
    }

    public SqliteTableDefinition AddConstraint(string definition)
    {
        Definitions.Add(definition);
        return this;
    }

    public SqliteTableDefinition RemoveColumn(string column)
    {
        Definitions.RemoveAll(definition => IsTableConstraint(definition)
            ? Mentions(definition, column)
            : string.Equals(GetColumnName(definition), column, StringComparison.OrdinalIgnoreCase));
        return this;
    }

    public bool RemoveNamedConstraint(string name)
    {
        var index = Definitions.FindIndex(definition =>
            IsTableConstraint(definition)
                && Tokenize(definition) is [var (keyword, _), var (constraintName, _), ..]
                && keyword.Equals("CONSTRAINT", StringComparison.OrdinalIgnoreCase)
                && constraintName.Equals(name, StringComparison.OrdinalIgnoreCase));

        if (index < 0)
            return false;

        Definitions.RemoveAt(index);
        return true;
    }

    public string ToSql(string quotedTable)
    {
        // A definition can end with a -- comment, which would swallow the comma written after it
        var definitions = Definitions.Select(definition => definition.Contains("--") ? $"{definition}\n" : definition);
        return $"CREATE TABLE {quotedTable} (\n    {string.Join(",\n    ", definitions)}\n) {Options}".Trim();
    }

    int? FindColumn(string column)
    {
        var index = Definitions.FindIndex(definition => string.Equals(GetColumnName(definition), column, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? null : index;
    }

    static string UnquoteIdentifier(string definition, int opening, int end)
    {
        var quote = definition[opening].ToString();
        var closing = quote == "[" ? "]" : quote;
        var body = definition[(opening + 1)..Math.Max(opening + 1, end - closing.Length)];
        return quote == "[" ? body : body.Replace(quote + quote, quote);
    }

    static int SkipQuotedOrComment(string sql, int offset)
    {
        foreach (var (opening, closing) in Enclosings)
        {
            if (string.CompareOrdinal(sql, offset, opening, 0, opening.Length) != 0)
                continue;

            return SkipUntilClosed(sql, offset + opening.Length, closing);
        }

        return offset;
    }

    static int SkipUntilClosed(string sql, int from, string closing)
    {
        while (true)
        {
            var end = sql.IndexOf(closing, from, StringComparison.Ordinal);
            if (end < 0)
                return sql.Length;

            from = end + closing.Length;
            var isDoubled = SelfEscapingQuotes.Contains(closing) && from < sql.Length && sql[from].ToString() == closing;
            if (!isDoubled)
                return from;

            from++;
        }
    }

    [GeneratedRegex(@"\G[a-z_][a-z0-9_$]*", RegexOptions.IgnoreCase)]
    private static partial Regex Word();
}
