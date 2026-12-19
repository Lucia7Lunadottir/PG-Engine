namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Номер частицы.</summary>
    [Node(Category = "Particle")]
    public sealed class Index : GraphNode
    {
        [Output]
        public float Value;
    }
}
