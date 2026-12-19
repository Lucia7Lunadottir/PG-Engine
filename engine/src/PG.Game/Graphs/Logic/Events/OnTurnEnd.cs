namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Мой ход закончился.</summary>
    [Node(Category = "Events")]
    [LogicEvent("callback")]
    [LogicMethod("OnTurnEnd")]
    public sealed class OnTurnEnd : GraphNode
    {
        [Output]
        public Flow Do;
    }
}
