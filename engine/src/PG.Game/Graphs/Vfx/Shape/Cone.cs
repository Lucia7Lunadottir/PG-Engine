namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Конус.</summary>
    [Node(Category = "Shape")]
    public sealed class Cone : GraphNode
    {
        [Output]
        public ShaderVector3 Position;

        [Output]
        public ShaderVector3 Direction;

        [Min(0f)]
        public float Radius = 0.5f;

        [Min(0f)]
        [Max(180f)]
        public float Angle = 25f;
    }
}
