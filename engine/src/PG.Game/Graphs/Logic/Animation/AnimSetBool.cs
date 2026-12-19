namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Аниматор: галочка параметра.</summary>
    [Node(Category = "Animation")]
    [LogicCode("$Target.Get<Animator>().SetBool(\"%Parameter\", $Value);")]
    public sealed class AnimSetBool : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        public string Parameter = "Grounded";

        [Input<bool>]
        public bool Value = true;
    }
}
