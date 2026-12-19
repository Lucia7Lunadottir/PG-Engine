namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Число.</summary>
    [Node(Category = "Input")]
    public sealed class Float : GraphNode
    {
        [Output<float>]
        public float Value = 1f;

        public string Name = "";
    }
}
