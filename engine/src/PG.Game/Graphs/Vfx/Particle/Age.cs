namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Возраст в секундах.</summary>
    [Node(Category = "Particle")]
    public sealed class Age : GraphNode
    {
        [Output]
        public float Value;
    }
}
