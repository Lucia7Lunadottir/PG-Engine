namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Два числа.</summary>
    [Node(Category = "Input", Name = "Vector2")]
    public sealed class Vector2Node : GraphNode
    {
        [Output]
        public ShaderVector2 Value;

        public float X;

        public float Y;
    }
}
