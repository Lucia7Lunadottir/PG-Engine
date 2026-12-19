namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Время, анимация.</summary>
    [Node(Category = "Input")]
    public sealed class Time : GraphNode
    {
        [Output]
        public float Value;
    }
}
