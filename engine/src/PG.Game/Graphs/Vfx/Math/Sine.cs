namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Синус, волна.</summary>
    [Node(Category = "Math")]
    public sealed class Sine : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
