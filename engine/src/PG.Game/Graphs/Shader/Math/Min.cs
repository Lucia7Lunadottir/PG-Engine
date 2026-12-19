namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Меньшее.</summary>
    [Node(Category = "Math", Name = "Min")]
    public sealed class MinNode : GraphNode
    {
        [Input<AnyValue>]
        public float A;

        [Input<AnyValue>]
        public float B;

        [Output]
        public AnyValue Result;
    }
}
