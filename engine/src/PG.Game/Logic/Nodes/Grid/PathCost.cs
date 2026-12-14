using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Сколько шагов стоит путь (болото дороже) — столько и тратить.</summary>
    [LogicNode("Grid", Out = "Value")]
    public static float PathCost(Vector3 from, Vector3 to, ObjectLink who) => Grid.PathCost(from, to, who);
}
