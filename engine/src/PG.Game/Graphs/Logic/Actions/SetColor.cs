namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Цвет материала.</summary>
    [Node(Category = "Actions")]
    [LogicCode("self.MeshRenderer.Material.Color = $Color;")]
    public sealed class SetColor : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<Color>]
        [Default("#ff8800")]
        public Color Color;

        [Output]
        public Flow Then;
    }
}
