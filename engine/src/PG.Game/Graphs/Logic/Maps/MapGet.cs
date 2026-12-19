namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Взять из словаря по ключу.</summary>
    [Node(Category = "Maps")]
    [LogicExpression("PgValue.Get(%Name, $Key)")]
    public sealed class MapGet : GraphNode
    {
        [Output]
        public AnyValue Value;

        [Kind("choice")]
        [ChoiceFrom("variables:map")]
        [Tooltip("переменная-словарь; нет ключа — пустое значение")]
        public string Name = "";

        [Input<string>]
        public string Key = "";
    }
}
