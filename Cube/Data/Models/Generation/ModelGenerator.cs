using Cube.Data.Models.Generation.Adapters;
using Cube.Data.Sql;
using Cube.Data.Sql.Migrations;

namespace Cube.Data.Models.Generation;

public static class ModelGenerator
{
    public static IReadOnlyList<string> GenerateInto(string directory, string @namespace, Database? database = null)
    {
        Directory.CreateDirectory(directory);

        return [.. Generate(@namespace, database).Select(model =>
        {
            var path = Path.Combine(directory, model.FileName);
            File.WriteAllText(path, model.Content);
            return path;
        })];
    }

    public static IReadOnlyList<GeneratedModel> Generate(string @namespace, Database? database = null)
    {
        database ??= Database.Instance;
        var migrationTable = MigrationManagerConfiguration.Resolve().TableName;

        var tables = DatabaseAdapter.ForDatabase(database).ReadTables().Where(table => table.Name != migrationTable).ToList();
        var classNames = tables.ToDictionary(table => table.Name, table => ModelSource.ToClassName(table.Name));

        return [.. tables.Select(table => new GeneratedModel(
            table.Name,
            classNames[table.Name],
            new ModelSource(table, @namespace, classNames, GetRelations(table, tables, classNames)).ToString()))];
    }

    // Relation names are the ones Cube PHP generates, so that a ported application answers the same JSON
    static List<GeneratedRelation> GetRelations(TableSchema table, IReadOnlyList<TableSchema> tables, IReadOnlyDictionary<string, string> classNames)
    {
        var relations = new List<GeneratedRelation>();
        var foreignKeyColumns = table.ForeignKeys.Select(foreignKey => foreignKey.Column.ToLowerInvariant()).ToHashSet();
        var fieldNames = table.Fields.Select(field => field.Name).ToHashSet();
        var ownerClass = classNames[table.Name];

        foreach (var foreignKey in table.ForeignKeys.Where(foreignKey => classNames.ContainsKey(foreignKey.ReferencedTable)))
        {
            var name = FirstFreeName(foreignKey.Column.ToLowerInvariant(), name => foreignKeyColumns.Contains(name) || relations.Any(relation => relation.Name == name));
            relations.Add(new GeneratedRelation(name, false, classNames[foreignKey.ReferencedTable], foreignKey.Column, foreignKey.ReferencedColumn));
        }

        var addedHasMany = new List<string>();
        foreach (var (source, foreignKey) in tables.Where(other => other.Name != table.Name).SelectMany(other => other.ForeignKeys.Select(foreignKey => (other, foreignKey))))
        {
            if (foreignKey.ReferencedTable != table.Name)
                continue;

            var sourceClass = classNames[source.Name];
            var plural = Pluralize(sourceClass.Replace(ownerClass, "", StringComparison.Ordinal));
            var name = FirstFreeName(plural, name => fieldNames.Contains(name) || addedHasMany.Contains(name));

            addedHasMany.Add(name);
            relations.Add(new GeneratedRelation(name, true, sourceClass, foreignKey.ReferencedColumn, foreignKey.Column));
        }

        return relations;
    }

    static string Pluralize(string name)
    {
        var plural = name.EndsWith('s') ? name : $"{name}s";
        plural = char.ToLowerInvariant(plural[0]) + plural[1..];
        return plural.EndsWith("ys", StringComparison.Ordinal) ? $"{plural[..^2]}ies" : plural;
    }

    static string FirstFreeName(string name, Func<string, bool> isTaken)
    {
        while (isTaken(name))
            name = $"_{name}";

        return name;
    }
}
