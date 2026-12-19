using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Путь по клеткам.</summary>
    [Node(Category = "Grid")]
    [LogicExpression("Grid.PathTo($From, $To, $Who)")]
    [LogicItems("vector3")]
    public sealed class GridPath : GraphNode
    {
        [Input]
        public Vector3 From;

        [Input]
        public Vector3 To;

        [Input]
        public ObjectLink Who;

        [Output]
        public ValueList Value;
    }
}
