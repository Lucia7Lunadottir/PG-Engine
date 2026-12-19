namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Мой ход начался, пошаговая.</summary>
    [Node(Category = "Events")]
    [LogicEvent("callback")]
    [LogicMethod("OnTurnStart")]
    public sealed class OnTurnStart : GraphNode
    {
        [Output]
        public Flow Do;
    }
}
