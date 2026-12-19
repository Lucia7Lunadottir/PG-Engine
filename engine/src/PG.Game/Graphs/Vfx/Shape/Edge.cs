namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Линия, отрезок.</summary>
    [Node(Category = "Shape")]
    public sealed class Edge : GraphNode
    {
        [Output]
        public ShaderVector3 Position;

        [Min(0f)]
        public float Length = 2f;
    }
}
