namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Убрать частицу.</summary>
    [Node(Category = "Flow")]
    public sealed class Kill : GraphNode
    {
        [Input, Output]
        public ParticleStream Particles;

        [Input]
        public float When;
    }
}
