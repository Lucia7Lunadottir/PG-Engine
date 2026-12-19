namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Цвет по жизни.</summary>
    [Node(Category = "Over life")]
    public sealed class Gradient : GraphNode
    {
        [Input]
        public float T;

        [Output]
        public ShaderVector3 RGB;

        [Output]
        public float Alpha;

        [Kind("gradient")]
        [GradientDefault(0f, "#ffcc66", 0f, 0.08f, "#ffc460", 1f, 0.85f, "#ff4a1a", 0.6f, 1f, "#ff330d", 0f)]
        public float[] Colors = [];
    }
}
