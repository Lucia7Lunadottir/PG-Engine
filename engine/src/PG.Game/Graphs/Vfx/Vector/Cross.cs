namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Векторное произведение.</summary>
    [Node(Category = "Vector")]
    public sealed class Cross : GraphNode
    {
        [Input]
        public ShaderVector3 A;

        [Input]
        public ShaderVector3 B;

        [Output]
        public ShaderVector3 Value;
    }
}
