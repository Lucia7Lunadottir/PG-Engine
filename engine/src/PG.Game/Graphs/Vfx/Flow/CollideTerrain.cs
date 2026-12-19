namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Удар о ландшафт.</summary>
    [Node(Category = "Flow")]
    public sealed class CollideTerrain : GraphNode
    {
        [Input, Output]
        public ParticleStream Particles;

        [Min(0f)]
        [Max(1f)]
        public float Bounce = 0.4f;

        [Min(0f)]
        [Max(1f)]
        public float Friction = 0.2f;

        public bool Kill;
    }
}
