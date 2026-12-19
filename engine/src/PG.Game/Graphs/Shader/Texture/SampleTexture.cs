namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Цвет из картинки, текстура.</summary>
    [Node(Category = "Texture")]
    public sealed class SampleTexture : GraphNode
    {
        [Input]
        public ShaderTexture Texture;

        [Input]
        public ShaderVector2 UV;

        [Output]
        public ShaderVector3 RGB;

        [Output]
        public float Alpha;
    }
}
