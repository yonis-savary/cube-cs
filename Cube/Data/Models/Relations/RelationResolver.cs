using Cube.Data.Sql;

namespace Cube.Data.Models.Relations;

public sealed class RelationResolver(Relation relation, IReadOnlyList<string> ownerPath, RelationTree subtree)
{
    internal void Enrich(IReadOnlyList<Model> models, Database database)
    {
        IEnumerable<Model> owners = models;
        foreach (var step in ownerPath)
            owners = owners.Select(owner => owner.References.GetValueOrDefault(step)).OfType<Model>();

        var ownerList = owners.ToList();
        var keys = ownerList.Select(owner => owner.Data.GetValueOrDefault(relation.FromColumn)).OfType<object>().Distinct().ToList();
        var targetsByKey = FetchTargets(keys, database)
            .Where(target => target.Data.GetValueOrDefault(relation.ToColumn) is not null)
            .GroupBy(target => target.Data[relation.ToColumn]!)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var owner in ownerList)
        {
            var found = owner.Data.GetValueOrDefault(relation.FromColumn) is { } key ? targetsByKey.GetValueOrDefault(key) : null;
            owner.SetReference(relation.Name, found ?? new List<Model>());
        }
    }

    List<Model> FetchTargets(List<object> keys, Database database)
    {
        if (keys.Count == 0)
            return [];

        var prototype = Model.Instanciate(relation.TargetType);
        var table = prototype.GetTable();

        return Model.SelectQuery<Model>(prototype)
            .ExploreTree(relation.TargetType, subtree, table)
            .Where(relation.ToColumn, keys, "=", table)
            .FetchModels(database);
    }
}
