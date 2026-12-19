namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Быстрота частицы.</summary>
    [Node(Category = "Particle")]
    public sealed class Speed : GraphNode
    {
        [Output]
        public float Value;
    }
}
