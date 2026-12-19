namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Цвет частицы.</summary>
    [Node(Category = "Particle")]
    public sealed class ParticleColor : GraphNode
    {
        [Output]
        public ShaderVector3 RGB;
    }
}
