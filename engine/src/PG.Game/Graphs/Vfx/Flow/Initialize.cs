namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Рождение: место, скорость, жизнь.</summary>
    [Node(Category = "Flow")]
    public sealed class Initialize : GraphNode
    {
        [Input, Output]
        public ParticleStream Particles;

        [Input]
        public ShaderVector3 Position;

        [Input]
        public ShaderVector3 Velocity;

        [Input<float>]
        [Min(0f)]
        public float Lifetime = 2f;

        [Input<float>]
        [Min(0f)]
        public float Size = 0.2f;

        [Input]
        public ShaderVector3 Color;

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Alpha = 1f;

        [Input<float>]
        public float Angle;

        [Input<float>]
        public float Spin;
    }
}
