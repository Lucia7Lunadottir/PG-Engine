namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Аниматор: триггер.</summary>
    [Node(Category = "Animation")]
    [LogicCode("$Target.Get<Animator>().SetTrigger(\"%Parameter\");")]
    public sealed class AnimSetTrigger : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        public string Parameter = "Jump";
    }
}
