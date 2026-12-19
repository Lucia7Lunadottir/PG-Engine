namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Перегиб провода, точка.</summary>
    [Node(Category = "Input", Look = "reroute")]
    public sealed class Reroute : GraphNode
    {
        [Input]
        public PassThrough In;

        [Output]
        public PassThrough Out;
    }
}
