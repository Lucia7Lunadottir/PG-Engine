namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Место в мире, позиция.</summary>
    [Node(Category = "Input")]
    public sealed class WorldPosition : GraphNode
    {
        [Output]
        public ShaderVector3 Position;
    }
}
