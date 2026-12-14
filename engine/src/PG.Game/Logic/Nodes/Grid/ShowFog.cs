using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Туман войны: видно только эти клетки (например, из VisibleCells), остальные — в тумане.</summary>
    [LogicNode("Grid")] public static void ShowFog(Vector3[] visible) => Grid.ShowFog(visible);
}
