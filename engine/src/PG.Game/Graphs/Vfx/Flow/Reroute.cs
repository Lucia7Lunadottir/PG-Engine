namespace PG;

public sealed partial class VfxNodeGraph
{
    /// <summary>Перегиб провода, точка.</summary>
    [Node(Category = "Flow", Look = "reroute")]
    public sealed class Reroute : GraphNode
    {
        [Input]
        public PassThrough In;

        [Output]
        public PassThrough Out;
    }
}
