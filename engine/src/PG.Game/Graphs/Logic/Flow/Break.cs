namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Прервать цикл.</summary>
    [Node(Category = "Flow")]
    [LogicCode("break;")]
    public sealed class Break : GraphNode
    {
        [Input]
        public Flow Do;
    }
}
