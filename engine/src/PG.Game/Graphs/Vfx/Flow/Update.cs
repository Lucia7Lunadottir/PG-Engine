namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Каждый кадр: силы, тяжесть, торможение.</summary>
    [Node(Category = "Flow")]
    public sealed class Update : GraphNode
    {
        [Input, Output]
        public ParticleStream Particles;

        [Input]
        public ShaderVector3 Force;

        public float Gravity;

        [Input<float>]
        [Min(0f)]
        public float Drag;

        [Input]
        public ShaderVector3 Velocity;

        [Input]
        public ShaderVector3 Position;

        [Input]
        public ShaderVector3 Color;

        [Input]
        public float Alpha;

        [Input]
        public float Size;
    }
}
