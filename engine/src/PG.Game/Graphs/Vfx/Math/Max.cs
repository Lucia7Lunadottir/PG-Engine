namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Большее.</summary>
    [Node(Category = "Math", Name = "Max")]
    public sealed class MaxNode : GraphNode
    {
        [Input<AnyValue>]
        public float A;

        [Input<AnyValue>]
        public float B;

        [Output]
        public AnyValue Result;
    }
}
