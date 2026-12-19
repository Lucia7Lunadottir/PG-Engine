using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Куда можно дойти, клетки хода.</summary>
    [Node(Category = "Grid")]
    [LogicExpression("Grid.ReachablePlaces($From, $Steps, $Who)")]
    [LogicItems("vector3")]
    public sealed class ReachableCells : GraphNode
    {
        [Input]
        public Vector3 From;

        [Input<float>]
        [Min(0f)]
        [Max(1000f)]
        public float Steps = 4f;

        [Input]
        public ObjectLink Who;

        [Output]
        public ValueList Value;
    }
}
