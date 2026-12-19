namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Умножить.</summary>
    [Node(Category = "Math")]
    public sealed class Multiply : GraphNode
    {
        [Input<AnyValue>]
        public float A = 1f;

        [Input<AnyValue>]
        public float B = 1f;

        [Output]
        public AnyValue Result;
    }
}
