namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Перегиб провода, точка.</summary>
    [Node(Category = "Flow", Look = "reroute")]
    [LogicExpression("$In")]
    public sealed class Reroute : GraphNode
    {
        [Input]
        public PassThrough In;

        [Output]
        public PassThrough Out;
    }
}
