namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Цвет.</summary>
    [Node(Category = "Input", Name = "Color")]
    public sealed class ColorNode : GraphNode
    {
        [Output]
        public ShaderVector3 RGB;

        [Default("#ffb86c")]
        public Color Color;

        public string Name = "";
    }
}
