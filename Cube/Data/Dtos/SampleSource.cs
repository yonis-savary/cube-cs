using System.Text.Json;
using System.Text.Json.Nodes;
using Cube.Data.Dtos.Types;

namespace Cube.Data.Dtos;

public sealed class SampleSource(string rootName, JsonObject sample)
{
    readonly List<DtoClass> classes = [];
    readonly HashSet<string> takenNames = [];

    public IReadOnlyList<DtoClass> ToClasses()
    {
        classes.Clear();
        takenNames.Clear();
        AddClass(DtoNames.Unique(rootName, takenNames), sample);
        return [.. classes];
    }

    ClassType AddClass(string name, JsonObject values)
    {
        var properties = new List<DtoProperty>();
        classes.Add(new DtoClass(name, properties));

        // A sample only shows one value of each key: any of them may be null in another payload
        foreach (var (key, value) in values)
            properties.Add(new DtoProperty(key, TypeOf(name, key, value), IsNullable: true, IsRequired: true));

        return new ClassType(name);
    }

    DtoType TypeOf(string parentName, string key, JsonNode? value) => value switch
    {
        null => MixedType.Instance,
        JsonObject values => AddClass(DtoNames.Unique(parentName + DtoNames.PascalCase(key), takenNames), values),
        JsonArray { Count: 0 } => new ListType(MixedType.Instance),
        JsonArray values => new ListType(TypeOf(parentName, key, values[0])),
        _ => value.GetValueKind() switch
        {
            JsonValueKind.True or JsonValueKind.False => new ScalarType(Scalar.Bool),
            JsonValueKind.Number when value.AsValue().TryGetValue<long>(out _) => new ScalarType(Scalar.Int),
            JsonValueKind.Number => new ScalarType(Scalar.Float),
            _ => new ScalarType(Scalar.String),
        },
    };
}
