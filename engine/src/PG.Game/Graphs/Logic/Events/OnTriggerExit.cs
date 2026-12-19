using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вышел из зоны, триггер.</summary>
    [Node(Category = "Events")]
    [LogicEvent("contact")]
    public sealed class OnTriggerExit : GraphNode
    {
        [Output]
        public Flow Do;

        [Output]
        [LogicValue("contact.Other")]
        public ObjectLink Other;

        [Output]
        [LogicValue("contact.Point")]
        public Vector3 Point;
    }
}
