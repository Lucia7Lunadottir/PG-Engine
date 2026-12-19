namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Разобрать свою структуру на поля.</summary>
    [Node(Category = "Vector")]
    public sealed class Split : GraphNode
    {
        [Input]
        public ShaderVector3 X;

        [Output]
        public float R;

        [Output]
        public float G;

        [Output]
        public float B;
    }
}
