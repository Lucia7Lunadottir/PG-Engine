namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Этот объект, я.</summary>
    [Node(Category = "Objects")]
    [LogicExpression("self")]
    public sealed class Self : GraphNode
    {
        [Output]
        public ObjectLink Value;
    }
}
