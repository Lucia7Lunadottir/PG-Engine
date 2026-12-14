using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Подсветить клетки (места клеток, например из ReachableCells).</summary>
    [LogicNode("Grid")] public static void ShowCells(Vector3[] places) => Grid.Show(places);
}
