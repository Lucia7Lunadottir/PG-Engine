namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Умножить числа.</summary>
    [Node(Category = "Math")]
    public sealed class MultiplyFloat : GraphNode
    {
        [Input<float>]
        public float A = 1f;

        [Input<float>]
        public float B = 1f;

        [Output]
        public float Result;
    }
}
