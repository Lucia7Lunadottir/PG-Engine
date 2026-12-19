namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Цикл от и до, for.</summary>
    [Node(Category = "Flow")]
    public sealed class ForLoop : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<float>]
        public int First;

        [Input<float>]
        public int Last = 9;

        [Output]
        public Flow Body;

        [Output]
        [LogicValue("i_@")]
        public float Index;

        [Output]
        public Flow Completed;
    }
}
