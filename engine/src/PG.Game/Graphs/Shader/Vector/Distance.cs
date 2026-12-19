namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Расстояние.</summary>
    [Node(Category = "Vector")]
    public sealed class Distance : GraphNode
    {
        [Input]
        public ShaderVector3 A;

        [Input]
        public ShaderVector3 B;

        [Output]
        public float Value;
    }
}
