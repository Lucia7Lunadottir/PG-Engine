namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Размер частицы.</summary>
    [Node(Category = "Particle")]
    public sealed class ParticleSize : GraphNode
    {
        [Output]
        public float Value;
    }
}
