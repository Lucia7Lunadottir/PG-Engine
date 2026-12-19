namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Дробная часть, повтор.</summary>
    [Node(Category = "Math")]
    public sealed class Fraction : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
