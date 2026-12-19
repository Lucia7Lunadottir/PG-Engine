namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Где частица.</summary>
    [Node(Category = "Particle")]
    public sealed class ParticlePosition : GraphNode
    {
        [Output]
        public ShaderVector3 Position;
    }
}
