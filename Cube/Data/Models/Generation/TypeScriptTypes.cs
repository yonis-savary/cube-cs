using Cube.Core;
using Cube.Data.Models.Relations;

namespace Cube.Data.Models.Generation;

public static class TypeScriptTypes
{
    public static string OfDiscoveredModels() =>
        Of(Autoloader.ClassesThatExtends<Model>().Where(type => type != typeof(Row)).OrderBy(type => type.Name, StringComparer.Ordinal));

    public static string Of(IEnumerable<Type> modelTypes) => string.Join("\n\n", modelTypes.Select(Of)) + "\n";

    public static string Of(Type modelType)
    {
        var prototype = Model.Instanciate(modelType);
        var fields = prototype.GetFields();
        var members = fields.Values.Select(FieldMember)
            .Concat(prototype.GetRelations().Select(relation => RelationMember(relation, fields)));

        return $$"""
            export type {{modelType.Name}} = {
            {{string.Join("\n", members.Select(member => $"    {member}"))}}
            }
            export type {{PluralOf(modelType.Name)}} = Array<{{modelType.Name}}>
            """;
    }

    static string FieldMember(ModelField field)
    {
        // A decimal leaves Cube as a string so that no digit is lost, and a date as its ISO text
        var type = field.Type switch
        {
            FieldType.Integer or FieldType.Float => "number",
            FieldType.Boolean => "boolean",
            FieldType.Json or FieldType.Jsonb => "unknown",
            _ => "string",
        };

        var isOptional = field.IsNullable && !field.IsAutoIncrement;
        return $"{field.Name}{(isOptional ? "?" : "")}: {type}";
    }

    static string RelationMember(Relation relation, IReadOnlyDictionary<string, ModelField> fields)
    {
        var target = relation.TargetType.Name;
        if (relation.HoldsMany)
            return $"{relation.Name}?: Array<{target}>";

        var isOptional = fields.TryGetValue(relation.FromColumn, out var field) && field.IsNullable;
        return $"{relation.Name}{(isOptional ? "?" : "")}: {target}";
    }

    static string PluralOf(string name) => name.EndsWith('y') ? $"{name[..^1]}ies" : $"{name}s";
}
