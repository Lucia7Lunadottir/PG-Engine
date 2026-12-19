namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Для каждого в массиве, цикл.</summary>
    [Node(Category = "Flow")]
    public sealed class ForEach : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ValueList Array;

        [Output]
        public Flow Body;

        [Output]
        [LogicValue("item_@")]
        public AnyValue Item;

        [Output]
        [LogicValue("index_@")]
        public float Index;

        [Output]
        public Flow Completed;
    }
}
