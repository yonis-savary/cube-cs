using Cube.Data.Models;

namespace Cube.Data.Sql.Queries;

public sealed class Field
{
    public Field(string? table = null, string? column = null, string? expression = null, string? alias = null, Type? modelType = null, ModelField? modelField = null)
    {
        if (expression is null && (table is null || column is null))
            throw new ArgumentException("A selected field needs either a table and a column, or an expression");

        Table = table is null ? null : Identifier.AssertName(table);
        Column = column is null ? null : Identifier.AssertColumn(column);
        Expression = expression;
        Alias = alias is null ? null : Identifier.AssertName(alias);
        ModelType = modelType;
        ModelField = modelField;
    }

    public string? Table { get; }

    public string? Column { get; }

    public string? Expression { get; }

    public string? Alias { get; }

    public Type? ModelType { get; }

    public ModelField? ModelField { get; }
}
