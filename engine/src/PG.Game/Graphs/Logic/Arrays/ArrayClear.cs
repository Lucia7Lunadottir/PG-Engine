namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Очистить массив.</summary>
    [Node(Category = "Arrays")]
    [LogicCode("%Name = [];")]
    public sealed class ArrayClear : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:[]")]
        [Tooltip("переменная-массив этого графа")]
        public string Name = "Targets";
    }
}
