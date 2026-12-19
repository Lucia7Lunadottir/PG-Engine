namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Сменить знак.</summary>
    [Node(Category = "Math")]
    public sealed class Negate : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
