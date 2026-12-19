namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Край, ободок, контур.</summary>
    [Node(Category = "Procedural")]
    public sealed class Fresnel : GraphNode
    {
        [Input<float>]
        [Min(0f)]
        public float Power = 3f;

        [Output]
        public float Value;
    }
}
