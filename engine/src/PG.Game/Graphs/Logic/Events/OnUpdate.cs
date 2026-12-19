namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Каждый кадр, обновление.</summary>
    [Node(Category = "Events")]
    [LogicEvent("update")]
    public sealed class OnUpdate : GraphNode
    {
        [Output]
        public Flow Do;
    }
}
