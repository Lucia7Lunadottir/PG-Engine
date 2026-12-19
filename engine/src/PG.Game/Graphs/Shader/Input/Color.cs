namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Цвет.</summary>
    [Node(Category = "Input", Name = "Color")]
    public sealed class ColorNode : GraphNode
    {
        [Output]
        public ShaderVector3 RGB;

        public string Name = "";

        [Default("#b48ce8")]
        public Color Color;
    }
}
