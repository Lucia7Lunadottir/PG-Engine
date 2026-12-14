using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Середина клетки, выровнять по сетке.</summary>
    [LogicNode("Grid", Out = "Value")]
    public static Vector3 SnapToCell(Vector3 place) => Grid.Snap(place);
}
