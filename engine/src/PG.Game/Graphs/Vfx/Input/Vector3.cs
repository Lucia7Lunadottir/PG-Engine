using System.Numerics;

namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Три числа.</summary>
    [Node(Category = "Input", Name = "Vector3")]
    public sealed class Vector3Node : GraphNode
    {
        [Output<ShaderVector3>]
        public Vector3 Value;

        public string Name = "";
    }
}
