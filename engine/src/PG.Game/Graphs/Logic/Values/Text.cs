namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Текст, строка.</summary>
    [Node(Category = "Values")]
    [LogicExpression("$Value")]
    public sealed class Text : GraphNode
    {
        [Output<string>]
        [TextArea]
        public string Value = "";
    }
}
