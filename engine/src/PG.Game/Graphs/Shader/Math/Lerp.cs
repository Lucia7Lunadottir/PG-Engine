namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Смешать, плавный переход.</summary>
    [Node(Category = "Math")]
    public sealed class Lerp : GraphNode
    {
        [Input<AnyValue>]
        public float A;

        [Input<AnyValue>]
        public float B = 1f;

        [Input<float>]
        public float T = 0.5f;

        [Output]
        public AnyValue Result;
    }
}
