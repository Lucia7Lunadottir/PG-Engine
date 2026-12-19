namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Ждать, пока придут все подключённые входы A–D, потом Completed; Reset — начать заново.</summary>
    [Node(Category = "Flow")]
    public sealed class Merge : GraphNode
    {
        [Input]
        public Flow A;

        [Input]
        public Flow B;

        [Input]
        public Flow C;

        [Input]
        public Flow D;

        [Input]
        public Flow Reset;

        [Output]
        public Flow Completed;
    }
}
