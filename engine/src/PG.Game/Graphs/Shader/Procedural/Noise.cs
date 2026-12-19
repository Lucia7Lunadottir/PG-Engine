namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Шум, облака.</summary>
    [Node(Category = "Procedural")]
    public sealed class Noise : GraphNode
    {
        [Input]
        public ShaderVector2 UV;

        [Input<float>]
        [Min(0f)]
        public float Scale = 10f;

        [Input<float>]
        [Min(1f)]
        [Max(8f)]
        public float Detail = 1f;

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Roughness = 0.5f;

        [Input<float>]
        [Min(0f)]
        public float Contrast = 1f;

        [Output]
        public float Value;
    }
}
