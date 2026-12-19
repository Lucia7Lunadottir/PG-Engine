namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Что позади, стекло, вода.</summary>
    [Node(Category = "Screen")]
    public sealed class SceneColor : GraphNode
    {
        [Input]
        public ShaderVector2 Shift;

        [Output]
        public ShaderVector3 RGB;
    }
}
