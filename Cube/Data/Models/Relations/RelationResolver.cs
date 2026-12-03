using Cube.Data.Sql;

namespace Cube.Data.Models.Relations;

public sealed class RelationResolver(Relation relation, IReadOnlyList<string> ownerPath, RelationTree subtree)
{
    internal async ValueTask EnrichCore(bool async, IReadOnlyList<Model> models, Database database, CancellationToken cancellation)
    {
        IEnumerable<Model> owners = models;
        foreach (var step in ownerPath)
            owners = owners.Select(owner => owner.References.GetValueOrDefault(step)).OfType<Model>();

        var ownerList = owners.ToList();
        var keys = ownerList.Select(owner => owner.Data.GetValueOrDefault(relation.FromColumn)).OfType<object>().Distinct().ToList();
        var targetsByKey = (await FetchTargets(async, keys, database, cancellation))
            .Where(target => target.Data.GetValueOrDefault(relation.ToColumn) is not null)
            .GroupBy(target => target.Data[relation.ToColumn]!)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var owner in ownerList)
        {
            var found = owner.Data.GetValueOrDefault(relation.FromColumn) is { } key ? targetsByKey.GetValueOrDefault(key) : null;
            owner.SetReference(relation.Name, found ?? new List<Model>());
        }
    }

    async ValueTask<List<Model>> FetchTargets(bool async, List<object> keys, Database database, CancellationToken cancellation)
    {
        if (keys.Count == 0)
            return [];

        var prototype = Model.Instanciate(relation.TargetType);
        var table = prototype.GetTable();

        return await Model.SelectQuery<Model>(prototype)
            .ExploreTree(relation.TargetType, subtree, table)
            .Where(relation.ToColumn, keys, "=", table)
            .FetchModelsCore(async, database, cancellation);
    }
}
