namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Длина 1, нормализовать.</summary>
    [Node(Category = "Math")]
    public sealed class Normalize : GraphNode
    {
        [Input]
        public AnyValue X;

        [Output]
        public AnyValue Result;
    }
}
