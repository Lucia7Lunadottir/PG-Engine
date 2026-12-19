namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Шахматка, клетки.</summary>
    [Node(Category = "Procedural")]
    public sealed class Checker : GraphNode
    {
        [Input]
        public ShaderVector2 UV;

        [Input<float>]
        [Min(0f)]
        public float Scale = 4f;

        [Output]
        public float Value;
    }
}
