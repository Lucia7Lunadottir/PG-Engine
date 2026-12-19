namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вызвать свой метод.</summary>
    [Node(Category = "Flow")]
    public sealed class Call : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("methods")]
        [Tooltip("свой метод этого графа (узел Method)")]
        public string Name = "Open";
    }
}
