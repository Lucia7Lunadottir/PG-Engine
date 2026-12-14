using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Клетка под курсором, мышь.</summary>
    [LogicNode("Grid", Out = "Value")]
    public static Vector3 PointerCell() => Pointer.Cell;
}
