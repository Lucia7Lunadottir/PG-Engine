using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Клетки, которые видно (туман войны).</summary>
    [Node(Category = "Grid")]
    [LogicExpression("Grid.VisiblePlaces($From, $Radius)")]
    [LogicItems("vector3")]
    public sealed class VisibleCells : GraphNode
    {
        [Input]
        public Vector3 From;

        [Input<float>]
        [Min(0f)]
        [Max(1000f)]
        public float Radius = 5f;

        [Output]
        public ValueList Value;
    }
}
