namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Вычесть, минус.</summary>
    [Node(Category = "Math")]
    public sealed class Subtract : GraphNode
    {
        [Input<AnyValue>]
        public float A;

        [Input<AnyValue>]
        public float B;

        [Output]
        public AnyValue Result;
    }
}
