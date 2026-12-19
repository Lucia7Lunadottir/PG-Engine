namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Убрать из массива.</summary>
    [Node(Category = "Arrays")]
    [LogicCode("%Name = PgArray.Without(%Name, $Value);")]
    public sealed class ArrayRemove : GraphNode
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
