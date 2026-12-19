namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Записать переменную.</summary>
    [Node(Category = "Actions")]
    [LogicCode("%Name = $Value;")]
    public sealed class SetVariable : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables")]
        [Tooltip("переменная этого графа")]
        public string Name = "Speed";

        [Input<AnyValue>]
        public float Value;
    }
}
