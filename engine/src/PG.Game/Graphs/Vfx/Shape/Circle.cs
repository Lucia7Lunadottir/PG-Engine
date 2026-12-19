namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Круг, кольцо.</summary>
    [Node(Category = "Shape")]
    public sealed class Circle : GraphNode
    {
        [Output]
        public ShaderVector3 Position;

        [Output]
        public ShaderVector3 Direction;

        [Min(0f)]
        public float Radius = 1f;

        public bool Surface = true;
    }
}
