namespace Cube.Data.Models;

public sealed class RelationTree
{
    readonly Dictionary<string, RelationTree> children = [];

    public IReadOnlyDictionary<string, RelationTree> Children => children;

    public static RelationTree From(IEnumerable<string> relations)
    {
        var tree = new RelationTree();
        foreach (var relation in relations)
            tree.Add(relation.Split('.'));

        return tree;
    }

    void Add(IEnumerable<string> path)
    {
        var node = this;
        foreach (var step in path)
        {
            if (!node.children.TryGetValue(step, out var child))
                node.children[step] = child = new RelationTree();

            node = child;
        }
    }
}
