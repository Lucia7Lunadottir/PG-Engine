namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Округлить вниз.</summary>
    [Node(Category = "Math")]
    public sealed class Floor : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
