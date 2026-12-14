using System.Numerics;

namespace PG.Logic;

public static partial class GridNodes
{
    /// <summary>Шагов между клетками.</summary>
    [LogicNode("Grid", Out = "Value")]
    public static float GridSteps(Vector3 a, Vector3 b) => Grid.StepsBetween(a, b);
}
