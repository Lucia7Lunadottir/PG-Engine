namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Положить в словарь по ключу.</summary>
    [Node(Category = "Maps")]
    [LogicCode("%Name[$Key] = $Value;")]
    public sealed class MapSet : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:map")]
        [Tooltip("переменная-словарь этого графа")]
        public string Name = "";

        [Input<string>]
        public string Key = "";

        [Input]
        public AnyValue Value;
    }
}
