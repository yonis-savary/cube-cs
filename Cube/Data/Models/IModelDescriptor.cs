namespace Cube.Data.Models;

public interface IModelDescriptor
{
    static abstract string Table { get; }

    static abstract string? PrimaryKey { get; }

    static abstract IReadOnlyDictionary<string, ModelField> Fields { get; }
}
