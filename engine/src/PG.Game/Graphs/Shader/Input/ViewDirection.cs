namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Направление взгляда, камера.</summary>
    [Node(Category = "Input")]
    public sealed class ViewDirection : GraphNode
    {
        [Output]
        public ShaderVector3 Direction;
    }
}
