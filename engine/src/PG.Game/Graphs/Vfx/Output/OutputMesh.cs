namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Нарисовать моделями.</summary>
    [Node(Category = "Output")]
    public sealed class OutputMesh : GraphNode
    {
        [Input]
        public ParticleStream Particles;

        [Input]
        public ShaderVector3 Color;

        [Input]
        public float Alpha;

        [Input]
        public float Size;

        public ModelLink Model;

        [Choice("Additive", "Transparent")]
        public string Blend = "Additive";

        [Min(0f)]
        public float Glow = 1f;
    }
}
