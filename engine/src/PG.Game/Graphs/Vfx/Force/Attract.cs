namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Притянуть к точке.</summary>
    [Node(Category = "Force")]
    public sealed class Attract : GraphNode
    {
        [Input]
        public ShaderVector3 Target;

        [Input<float>]
        public float Strength = 5f;

        [Output]
        public ShaderVector3 Force;
    }
}
