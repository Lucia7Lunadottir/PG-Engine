namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Объекты с меткой, массив.</summary>
    [Node(Category = "Objects")]
    [LogicExpression("PgArray.Tagged($Tag)")]
    [LogicItems("object")]
    public sealed class ObjectsWithTag : GraphNode
    {
        [Input<string>]
        public string Tag = "Enemy";

        [Output]
        public ValueList Value;
    }
}
