namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Прожитая часть жизни, от 0 до 1.</summary>
    [Node(Category = "Particle")]
    public sealed class Life : GraphNode
    {
        [Output]
        public float Value;
    }
}
