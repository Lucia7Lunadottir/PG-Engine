namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Степень.</summary>
    [Node(Category = "Math")]
    public sealed class Power : GraphNode
    {
        [Input<AnyValue>]
        public float A = 1f;

        [Input<AnyValue>]
        public float B = 1f;

        [Output]
        public AnyValue Result;
    }
}
