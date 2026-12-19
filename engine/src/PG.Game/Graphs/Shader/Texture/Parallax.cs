namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Рельеф с глубиной: кирпич, камни, POM.</summary>
    [Node(Category = "Texture")]
    public sealed class Parallax : GraphNode
    {
        [Input]
        public ShaderTexture Texture;

        [Input, Output]
        public ShaderVector2 UV;

        [Input<float>]
        [Min(0f)]
        public float Depth = 0.1f;

        [Input<float>]
        [Min(4f)]
        [Max(64f)]
        public float Steps = 24f;
    }
}
