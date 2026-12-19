namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Ограничить.</summary>
    [Node(Category = "Math")]
    public sealed class Clamp : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Input<AnyValue>]
        public float Min;

        [Input<AnyValue>]
        public float Max = 1f;

        [Output]
        public AnyValue Result;
    }
}
