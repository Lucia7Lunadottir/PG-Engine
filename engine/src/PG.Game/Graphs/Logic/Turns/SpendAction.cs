namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Потратить действие (если можно).</summary>
    [Node(Category = "Turns")]
    [LogicBranch("Turns.Spend($Target, (int)$Count)")]
    public sealed class SpendAction : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Input<float>]
        [Min(0f)]
        [Max(100f)]
        public int Count = 1;

        [Output]
        public Flow True;

        [Output]
        public Flow False;
    }
}
