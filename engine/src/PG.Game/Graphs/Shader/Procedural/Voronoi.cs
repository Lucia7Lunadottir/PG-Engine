namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Ячейки, камни, трещины.</summary>
    [Node(Category = "Procedural")]
    public sealed class Voronoi : GraphNode
    {
        [Input]
        public ShaderVector2 UV;

        [Input<float>]
        [Min(0f)]
        public float Scale = 5f;

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Randomness = 1f;

        [Output]
        public float Value;
    }
}
