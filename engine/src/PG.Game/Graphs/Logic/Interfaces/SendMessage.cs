namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вызвать метод интерфейса у объекта.</summary>
    [Node(Category = "Interfaces")]
    public sealed class SendMessage : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Input]
        public AnyValue Value;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("interfaces")]
        [Tooltip("интерфейс проекта (.pginterface)")]
        public string Interface = "IInteractable";

        [Kind("choice")]
        [ChoiceFrom("interface_methods")]
        [Tooltip("метод выбранного интерфейса")]
        public string Method = "Interact";
    }
}
