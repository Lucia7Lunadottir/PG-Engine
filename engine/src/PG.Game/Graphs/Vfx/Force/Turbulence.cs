namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Вихри, ветер.</summary>
    [Node(Category = "Force")]
    public sealed class Turbulence : GraphNode
    {
        [Input<float>]
        public float Strength = 1f;

        [Output]
        public ShaderVector3 Force;

        [Min(0f)]
        public float Scale = 1f;

        public float Speed = 1f;
    }
}
