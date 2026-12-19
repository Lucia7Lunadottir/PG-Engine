namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Шар.</summary>
    [Node(Category = "Shape")]
    public sealed class Sphere : GraphNode
    {
        [Output]
        public ShaderVector3 Position;

        [Output]
        public ShaderVector3 Direction;

        [Min(0f)]
        public float Radius = 1f;

        public bool Surface;
    }
}
