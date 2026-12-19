namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Время, анимация.</summary>
    [Node(Category = "Input", Name = "Time")]
    public sealed class TimeNode : GraphNode
    {
        [Output]
        public float Time;
    }
}
