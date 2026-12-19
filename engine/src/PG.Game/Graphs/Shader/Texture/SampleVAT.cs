namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Пока не работает.</summary>
    [Node(Category = "Texture")]
    public sealed class SampleVAT : GraphNode
    {
        [Input]
        public ShaderTexture Texture;

        [Input]
        public float Time;

        [Output]
        public ShaderVector3 Offset;

        [Output]
        public ShaderVector3 Normal;
    }
}
