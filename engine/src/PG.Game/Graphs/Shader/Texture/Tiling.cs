namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Повтор и прокрутка картинки.</summary>
    [Node(Category = "Texture")]
    public sealed class Tiling : GraphNode
    {
        [Input, Output]
        public ShaderVector2 UV;

        [Input<float>]
        public float X = 1f;

        [Input<float>]
        public float Y = 1f;

        [Input<float>]
        public float ScrollX;

        [Input<float>]
        public float ScrollY;
    }
}
