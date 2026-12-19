namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Аниматор: действие 1–3.</summary>
    [Node(Category = "Animation")]
    [LogicCode("{ var animator = $Target.Get<Animator>(); animator.Play((int)%Action); $Target.Set(animator); }")]
    public sealed class AnimPlayAction : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        [Min(1f)]
        [Max(3f)]
        public int Action = 1;
    }
}
