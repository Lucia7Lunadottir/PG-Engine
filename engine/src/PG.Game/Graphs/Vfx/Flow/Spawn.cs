namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Создать копию префаба, Instantiate.</summary>
    [Node(Category = "Flow")]
    public sealed class Spawn : GraphNode
    {
        [Input<float>]
        [Min(0f)]
        public float Rate = 100f;

        [Output]
        public ParticleStream Particles;

        public bool Loop = true;

        [Min(0.01f)]
        [ShowIf("Loop", false)]
        public float Duration = 5f;

        [Min(1f)]
        [Max(500000f)]
        public int Capacity = 5000;

        [Choice("World", "Local")]
        public string Space = "World";

        [Min(0.1f)]
        public float Bounds = 20f;

        public string Event = "";
    }
}
