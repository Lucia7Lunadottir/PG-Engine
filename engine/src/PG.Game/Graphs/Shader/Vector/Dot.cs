namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Скалярное произведение, угол.</summary>
    [Node(Category = "Vector")]
    public sealed class Dot : GraphNode
    {
        [Input]
        public ShaderVector3 A;

        [Input]
        public ShaderVector3 B;

        [Output]
        public float Value;
    }
}
