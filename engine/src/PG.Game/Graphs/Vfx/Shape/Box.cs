using System.Numerics;

namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Коробка.</summary>
    [Node(Category = "Shape")]
    public sealed class Box : GraphNode
    {
        [Output]
        public ShaderVector3 Position;

        [Default(1f, 1f, 1f)]
        public Vector3 Size;
    }
}
