using System.Numerics;

namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Случайная скорость.</summary>
    [Node(Category = "Force")]
    public sealed class RandomVelocity : GraphNode
    {
        [Output]
        public ShaderVector3 Velocity;

        [Default(-1f, 2f, -1f)]
        public Vector3 Min;

        [Default(1f, 4f, 1f)]
        public Vector3 Max;
    }
}
