using System.Numerics;

namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Тяжесть.</summary>
    [Node(Category = "Force")]
    public sealed class Gravity : GraphNode
    {
        [Output]
        public ShaderVector3 Force;

        [Default(0f, -9.81f, 0f)]
        public Vector3 Value;
    }
}
