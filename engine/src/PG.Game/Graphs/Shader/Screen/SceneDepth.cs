namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Глубина воды, пена у берега.</summary>
    [Node(Category = "Screen")]
    public sealed class SceneDepth : GraphNode
    {
        [Output]
        public float Meters;
    }
}
