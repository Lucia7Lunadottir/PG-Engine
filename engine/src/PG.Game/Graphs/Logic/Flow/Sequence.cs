namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>По очереди, последовательность.</summary>
    [Node(Category = "Flow")]
    public sealed class Sequence : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow First;

        [Output]
        public Flow Then;
    }
}
