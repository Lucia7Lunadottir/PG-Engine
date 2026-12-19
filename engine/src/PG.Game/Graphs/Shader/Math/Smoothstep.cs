namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Мягкий порог.</summary>
    [Node(Category = "Math")]
    public sealed class Smoothstep : GraphNode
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
