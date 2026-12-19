namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Преломление, глаз, лёд, стекло, IOR.</summary>
    [Node(Category = "Texture")]
    public sealed class Refraction : GraphNode
    {
        [Input, Output]
        public ShaderVector2 UV;

        [Input<float>]
        public float Depth = 0.05f;

        [Input<float>]
        [Min(1f)]
        [Max(3f)]
        public float IOR = 1.33f;
    }
}
