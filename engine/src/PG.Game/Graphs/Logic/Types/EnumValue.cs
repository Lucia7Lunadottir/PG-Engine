namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Значение своего перечисления.</summary>
    [Node(Category = "Types")]
    [LogicExpression("%Type.%Value")]
    public sealed class EnumValue : GraphNode
    {
        [Kind("choice")]
        [ChoiceFrom("enums")]
        [Tooltip("своё перечисление")]
        public string Type = "";

        [Output<AnyValue>]
        [Kind("choice")]
        [ChoiceFrom("enum_values")]
        [Tooltip("его значение")]
        public string Value = "";
    }
}
