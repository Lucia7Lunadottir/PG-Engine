namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Идти по пути.</summary>
    [Node(Category = "Grid")]
    public sealed class Walk : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ValueList Path;

        [Input<float>]
        [Min(0.01f)]
        [Max(100f)]
        public float Speed = 3f;

        [Output]
        public Flow Completed;
    }
}
