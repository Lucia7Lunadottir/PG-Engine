namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Собрать из R, G, B.</summary>
    [Node(Category = "Vector")]
    public sealed class Combine : GraphNode
    {
        [Input<float>]
        public float R;

        [Input<float>]
        public float G;

        [Input<float>]
        public float B;

        [Output]
        public ShaderVector3 RGB;

        [Output]
        public ShaderVector2 RG;
    }
}
