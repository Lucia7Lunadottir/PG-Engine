namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Объекты с именем, массив.</summary>
    [Node(Category = "Objects")]
    [LogicExpression("PgArray.Named($Name)")]
    [LogicItems("object")]
    public sealed class ObjectsNamed : GraphNode
    {
        [Input<string>]
        public string Name = "Door";

        [Output]
        public ValueList Value;
    }
}
