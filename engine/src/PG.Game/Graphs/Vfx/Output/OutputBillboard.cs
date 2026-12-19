namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Нарисовать квадратиками к камере.</summary>
    [Node(Category = "Output")]
    public sealed class OutputBillboard : GraphNode
    {
        [Input]
        public ParticleStream Particles;

        [Input]
        public ShaderVector3 Color;

        [Input]
        public float Alpha;

        [Input]
        public float Size;

        public TextureLink Texture;

        [Choice("Additive", "Transparent")]
        public string Blend = "Additive";

        [Min(0f)]
        public float Glow = 1f;

        [Choice("Camera", "Horizontal")]
        public string Facing = "Camera";

        [Min(0f)]
        public float Stretch;
    }
}
