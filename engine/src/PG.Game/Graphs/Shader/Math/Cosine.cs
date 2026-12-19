namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Косинус, волна.</summary>
    [Node(Category = "Math")]
    public sealed class Cosine : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
