namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Добавить в массив.</summary>
    [Node(Category = "Arrays")]
    [LogicCode("%Name = PgArray.With(%Name, $Value);")]
    public sealed class ArrayAdd : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public AnyValue Value;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:[]")]
        [Tooltip("переменная-массив этого графа")]
        public string Name = "Targets";
    }
}
