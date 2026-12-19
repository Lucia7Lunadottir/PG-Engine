namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Карта нормалей, рельеф.</summary>
    [Node(Category = "Texture")]
    public sealed class SampleNormal : GraphNode
    {
        [Input]
        public ShaderTexture Texture;

        [Input]
        public ShaderVector2 UV;

        [Input<float>]
        [Min(0f)]
        public float Strength = 1f;

        [Output]
        public ShaderVector3 Normal;
    }
}
