namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Если, условие, ветвление.</summary>
    [Node(Category = "Flow")]
    public sealed class Branch : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<bool>]
        public bool If = true;

        [Output]
        public Flow True;

        [Output]
        public Flow False;
    }
}
