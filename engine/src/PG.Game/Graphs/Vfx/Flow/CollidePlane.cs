namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Удар о пол.</summary>
    [Node(Category = "Flow")]
    public sealed class CollidePlane : GraphNode
    {
        [Input, Output]
        public ParticleStream Particles;

        public float Height;

        [Min(0f)]
        [Max(1f)]
        public float Bounce = 0.4f;

        [Min(0f)]
        [Max(1f)]
        public float Friction = 0.2f;

        public bool Kill;
    }
}
