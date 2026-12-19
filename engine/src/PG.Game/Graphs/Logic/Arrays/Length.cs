namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Длина массива.</summary>
    [Node(Category = "Arrays")]
    [LogicExpression("$Array.Length")]
    public sealed class Length : GraphNode
    {
        [Input]
        public ValueList Array;

        [Output]
        public float Result;
    }
}
