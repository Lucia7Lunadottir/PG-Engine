namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Пока, цикл while.</summary>
    [Node(Category = "Flow")]
    public sealed class While : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<bool>]
        public bool If = true;

        [Output]
        public Flow Body;

        [Output]
        public Flow Completed;
    }
}
