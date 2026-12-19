namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Источник: залп, взрыв.</summary>
    [Node(Category = "Flow")]
    public sealed class Burst : GraphNode
    {
        [Output]
        public ParticleStream Particles;

        [Min(1f)]
        [Max(500000f)]
        public int Count = 50;

        [Min(0f)]
        public float Every = 1f;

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
