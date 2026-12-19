namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Собрать свою структуру из полей.</summary>
    [Node(Category = "Types")]
    public sealed class Make : GraphNode
    {
        [Output]
        public AnyValue Value;

        [Kind("choice")]
        [ChoiceFrom("structs")]
        [Tooltip("своя структура: вход на каждое её поле")]
        public string Type = "";
    }
}
