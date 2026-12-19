namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Координаты картинки.</summary>
    [Node(Category = "Input", Name = "UV")]
    public sealed class UVNode : GraphNode
    {
        [Output]
        public ShaderVector2 UV;
    }
}
