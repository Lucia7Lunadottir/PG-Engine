namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Текст JSON — обратно в структуру, как JsonUtility.FromJson.</summary>
    [Node(Category = "Files")]
    [LogicExpression("JsonUtility.FromJson<%Type>(($Text).ToString())")]
    public sealed class FromJson : GraphNode
    {
        [Input]
        public string Text = "";

        [Output]
        public AnyValue Value;

        [Kind("choice")]
        [ChoiceFrom("structs")]
        [Tooltip("какую структуру прочитать (свои типы)")]
        public string Type = "";
    }
}
