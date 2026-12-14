using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Видно ли клетку: стены закрывают.</summary>
    [LogicNode("Grid")]
    public static bool CanSee(Vector3 from, Vector3 to) => Grid.CanSeePlace(from, to);
}
