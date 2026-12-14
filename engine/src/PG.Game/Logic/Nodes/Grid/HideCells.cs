using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Убрать подсветку клеток.</summary>
    [LogicNode("Grid")]
    public static void HideCells()
    {
        Grid.Hide();
    }
}
