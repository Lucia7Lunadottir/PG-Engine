namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Скорость частицы.</summary>
    [Node(Category = "Particle")]
    public sealed class ParticleVelocity : GraphNode
    {
        [Output]
        public ShaderVector3 Velocity;
    }
}
