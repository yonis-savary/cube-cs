namespace Cube.Data.Models.Generation;

public sealed record GeneratedRelation(string Name, bool HoldsMany, string TargetClass, string FromColumn, string ToColumn);
