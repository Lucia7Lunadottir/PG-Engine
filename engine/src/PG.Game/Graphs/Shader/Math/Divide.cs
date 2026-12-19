namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Разделить.</summary>
    [Node(Category = "Math")]
    public sealed class Divide : GraphNode
    {
        [Input<AnyValue>]
        public float A = 1f;

        [Input<AnyValue>]
        public float B = 1f;

        [Output]
        public AnyValue Result;
    }
}
