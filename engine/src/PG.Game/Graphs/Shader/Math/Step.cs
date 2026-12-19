namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Порог, ступенька.</summary>
    [Node(Category = "Math")]
    public sealed class Step : GraphNode
    {
        [Input<AnyValue>]
        public float A;

        [Input<AnyValue>]
        public float B = 0.5f;

        [Output]
        public AnyValue Result;
    }
}
