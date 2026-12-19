namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Кнопка держится.</summary>
    [Node(Category = "Values")]
    [LogicExpression("input.%Action.Held")]
    [LogicNeedsInput]
    public sealed class ButtonHeld : GraphNode
    {
        [Output]
        public bool Value;

        public string Action = "Jump";
    }
}
