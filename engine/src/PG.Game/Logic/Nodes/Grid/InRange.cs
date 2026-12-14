using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Достаёт ли: не дальше Range клеток и видно.</summary>
    [LogicNode("Grid")]
    public static bool InRange(Vector3 from, Vector3 to, float range = 3) => Grid.InRangePlace(from, to, range);
}
