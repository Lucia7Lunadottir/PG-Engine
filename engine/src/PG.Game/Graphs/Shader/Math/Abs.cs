namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Без знака, модуль.</summary>
    [Node(Category = "Math")]
    public sealed class Abs : GraphNode
    {
        [Input<AnyValue>]
        public float X;

        [Output]
        public AnyValue Result;
    }
}
