namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Ограничить от 0 до 1.</summary>
    [Node(Category = "Math")]
    public sealed class Saturate : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
