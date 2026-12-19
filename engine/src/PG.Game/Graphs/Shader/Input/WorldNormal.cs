namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Нормаль, куда смотрит поверхность.</summary>
    [Node(Category = "Input")]
    public sealed class WorldNormal : GraphNode
    {
        [Output]
        public ShaderVector3 Normal;
    }
}
