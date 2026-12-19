namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Число.</summary>
    [Node(Category = "Input")]
    public sealed class Float : GraphNode
    {
        public string Name = "";

        [Output<float>]
        public float Value = 1f;
    }
}
