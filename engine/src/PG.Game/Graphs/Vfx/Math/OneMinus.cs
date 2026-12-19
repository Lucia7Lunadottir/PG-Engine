namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Наоборот, инверсия.</summary>
    [Node(Category = "Math")]
    public sealed class OneMinus : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
