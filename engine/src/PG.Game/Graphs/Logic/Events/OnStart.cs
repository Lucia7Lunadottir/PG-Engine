namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>При старте: один раз.</summary>
    [Node(Category = "Events")]
    [LogicEvent("start")]
    public sealed class OnStart : GraphNode
    {
        [Output]
        public Flow Do;
    }
}
