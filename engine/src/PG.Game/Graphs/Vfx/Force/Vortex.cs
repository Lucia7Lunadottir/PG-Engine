namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Воронка, смерч.</summary>
    [Node(Category = "Force")]
    public sealed class Vortex : GraphNode
    {
        [Input<float>]
        public float Strength = 5f;

        [Input]
        public ShaderVector3 Center;

        [Output]
        public ShaderVector3 Force;

        public float Pull = 1f;
    }
}
