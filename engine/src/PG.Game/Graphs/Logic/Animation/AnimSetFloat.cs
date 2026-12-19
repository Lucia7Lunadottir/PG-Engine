namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Аниматор: число параметра.</summary>
    [Node(Category = "Animation")]
    [LogicCode("$Target.Get<Animator>().SetFloat(\"%Parameter\", $Value);")]
    public sealed class AnimSetFloat : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        public string Parameter = "Move";

        [Input<float>]
        public float Value = 1f;
    }
}
