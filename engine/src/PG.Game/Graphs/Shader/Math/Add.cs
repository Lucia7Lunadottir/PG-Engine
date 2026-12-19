namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Сложить, плюс.</summary>
    [Node(Category = "Math")]
    public sealed class Add : GraphNode
    {
        [Input<AnyValue>]
        public float A;

        [Input<AnyValue>]
        public float B;

        [Output]
        public AnyValue Result;
    }
}
