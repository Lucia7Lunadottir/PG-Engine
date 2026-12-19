namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Кнопка нажата, управление.</summary>
    [Node(Category = "Events")]
    [LogicEvent("button")]
    public sealed class OnButton : GraphNode
    {
        [Output]
        public Flow Do;

        [Kind("choice")]
        [ChoiceFrom("actions")]
        [Tooltip("действие из «Управления»")]
        public string Action = "Jump";

        [Choice("Pressed", "Released", "Held")]
        public string When = "Pressed";
    }
}
