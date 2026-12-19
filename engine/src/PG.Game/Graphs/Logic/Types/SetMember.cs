namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Поменять одно поле переменной-структуры.</summary>
    [Node(Category = "Types")]
    [LogicCode("%Name.%Member = $Value;")]
    public sealed class SetMember : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public AnyValue Value;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:struct")]
        [Tooltip("переменная-структура этого графа")]
        public string Name = "";

        [Kind("choice")]
        [ChoiceFrom("members")]
        [Tooltip("её поле")]
        public string Member = "";
    }
}
