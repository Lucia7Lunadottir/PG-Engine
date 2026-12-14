using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Убрать туман войны.</summary>
    [LogicNode("Grid")]
    public static void HideFog()
    {
        Grid.HideFog();
    }
}
