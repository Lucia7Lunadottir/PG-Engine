namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Длина массива.</summary>
    [Node(Category = "Vector")]
    public sealed class Length : GraphNode
    {
        [Input]
        public ShaderVector3 X;

        [Output]
        public float Value;
    }
}
