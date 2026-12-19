namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Числа копии из MeshInstances, буфер.</summary>
    [Node(Category = "Input")]
    public sealed class InstanceData : GraphNode
    {
        [Output]
        public ShaderVector3 RGB;

        [Output]
        public float X;

        [Output]
        public float Y;

        [Output]
        public float Z;

        [Output]
        public float W;
    }
}
