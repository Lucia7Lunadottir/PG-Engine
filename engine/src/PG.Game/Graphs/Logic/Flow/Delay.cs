namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Подождать секунды, задержка.</summary>
    [Node(Category = "Flow")]
    public sealed class Delay : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<float>]
        [Min(0f)]
        [Max(3600f)]
        public float Duration = 1f;

        [Output]
        public Flow Completed;
    }
}
