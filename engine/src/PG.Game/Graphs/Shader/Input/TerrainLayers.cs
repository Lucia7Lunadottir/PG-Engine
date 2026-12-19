namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Доли четырёх слоёв краски земли: Layer1…Layer4 в сумме 1. Только у Terrain.</summary>
    [Node(Category = "Input")]
    public sealed class TerrainLayers : GraphNode
    {
        [Output]
        public float Layer1;

        [Output]
        public float Layer2;

        [Output]
        public float Layer3;

        [Output]
        public float Layer4;
    }
}
