namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Потратить шаги (если можно).</summary>
    [Node(Category = "Turns")]
    [LogicBranch("Turns.SpendMoves($Target, (int)$Count)")]
    public sealed class SpendMoves : GraphNode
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
