namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Убрать из массива по номеру.</summary>
    [Node(Category = "Arrays")]
    [LogicCode("%Name = PgArray.WithoutAt(%Name, $Index);")]
    public sealed class ArrayRemoveAt : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:[]")]
        [Tooltip("переменная-массив этого графа")]
        public string Name = "Targets";

        [Input<float>]
        public int Index;
    }
}
