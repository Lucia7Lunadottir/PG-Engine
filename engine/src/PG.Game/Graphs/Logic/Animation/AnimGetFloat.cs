namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Аниматор: прочитать параметр.</summary>
    [Node(Category = "Animation")]
    [LogicExpression("$Target.Get<Animator>().GetFloat(\"%Parameter\")")]
    public sealed class AnimGetFloat : GraphNode
    {
        [Input]
        public ObjectLink Target;

        [Output]
        public float Value;

        public string Parameter = "Move";
    }
}
