namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Случайное число, своё у каждой частицы.</summary>
    [Node(Category = "Particle")]
    public sealed class Random : GraphNode
    {
        [Input<float>]
        public float Min;

        [Input<float>]
        public float Max = 1f;

        [Output]
        public float Value;
    }
}
