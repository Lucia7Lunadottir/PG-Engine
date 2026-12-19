namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вернуть значение из метода, return.</summary>
    [Node(Category = "Flow")]
    public sealed class Return : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public AnyValue Value;
    }
}
