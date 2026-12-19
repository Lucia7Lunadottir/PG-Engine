namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Картинка, текстура.</summary>
    [Node(Category = "Texture", Name = "Texture")]
    public sealed class TextureNode : GraphNode
    {
        [Output]
        public ShaderTexture Texture;

        public string Name = "";

        public TextureLink File;
    }
}
